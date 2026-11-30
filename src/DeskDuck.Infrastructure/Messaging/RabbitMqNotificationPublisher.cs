using System.Globalization;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>
/// Publishes notifications to RabbitMQ. The connection is opened for the first message, reused,
/// and replaced when it breaks or when the connection settings change.
/// </summary>
internal sealed partial class RabbitMqNotificationPublisher(
    LiveOptions<BrokerOptions> options,
    IRabbitMqConnector connector,
    TimeProvider timeProvider,
    ILogger<RabbitMqNotificationPublisher> logger) : INotificationPublisher, IAsyncDisposable
{
    /// <summary>The time limit for connecting, sending and the confirmation together.</summary>
    internal static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How long the broker keeps an unread message. System warnings and weather are outdated soon
    /// and should not be shown hours later.
    /// </summary>
    internal static readonly TimeSpan MessageLifetime = TimeSpan.FromMinutes(10);

    private const string ClientName = "DeskDuck publisher";

    // With confirmations, publishing only completes once the broker has accepted the message. It
    // fails if the message cannot be delivered to a queue. Without them, messages could get lost unnoticed.
    private static readonly CreateChannelOptions ConfirmedChannel = new(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true);

    // A channel must not be used by several callers at once, so the lock covers publishing too.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger _logger = logger;
    private OpenChannel? _open;
    private bool _isFailing;

    /// <inheritdoc/>
    public async Task<bool> PublishAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            using CancellationTokenSource timeout = new(PublishTimeout, timeProvider);
            using CancellationTokenSource linked =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

            BrokerOptions current = options.Value;
            IChannel channel = await GetChannelAsync(current, linked.Token);
            await channel.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: current.QueueName,
                mandatory: true,
                basicProperties: CreateProperties(message),
                body: NotificationSerializer.Serialize(message),
                cancellationToken: linked.Token);

            _isFailing = false;
            LogPublished(message.Source);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // A broker problem must not crash the caller; the result reports it.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            ReportFailure(ex, message.Source);

            // Start with a fresh connection next time. That also creates a missing queue again.
            await CloseAsync();
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Closes the connection.</summary>
    public async ValueTask DisposeAsync()
    {
        await CloseAsync();
        _gate.Dispose();
    }

    private static BasicProperties CreateProperties(NotificationMessage message) => new()
    {
        // Lets the app recognize a message that arrives twice.
        MessageId = string.IsNullOrWhiteSpace(message.Id) ? Guid.NewGuid().ToString("N") : message.Id,
        Persistent = true,
        ContentType = NotificationSerializer.ContentType,
        Expiration = MessageLifetime.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture),
    };

    private void ReportFailure(Exception exception, string? source)
    {
        // Callers may retry every few seconds, so only the first failure of an outage is logged in full.
        if (_isFailing)
        {
            LogStillFailing(source, exception.Message);
            return;
        }

        _isFailing = true;
        LogPublishFailed(exception, source);
    }

    private async Task<IChannel> GetChannelAsync(BrokerOptions current, CancellationToken cancellationToken)
    {
        if (_open is not null && _open.CanBeUsedWith(current))
            return _open.Channel;

        await CloseAsync();

        IConnection connection = await connector.ConnectAsync(current, ClientName, cancellationToken);
        try
        {
            IChannel channel = await connection.CreateChannelAsync(ConfirmedChannel, cancellationToken);
            await NotificationQueue.DeclareAsync(channel, current.QueueName, cancellationToken);
            _open = new OpenChannel(current, connection, channel);
            return channel;
        }
        catch
        {
            // Disposing the connection also closes a channel that was already opened.
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task CloseAsync()
    {
        if (_open is not { } open)
            return;

        _open = null;
        try
        {
            await open.Channel.DisposeAsync();
            await open.Connection.DisposeAsync();
        }
#pragma warning disable CA1031 // The connection is being replaced anyway.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogCloseFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Published a notification from {Source}")]
    private partial void LogPublished(string? source);

    [LoggerMessage(Level = LogLevel.Error, Message = "The notification from {Source} could not be published")]
    private partial void LogPublishFailed(Exception exception, string? source);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Publishing still fails for {Source}: {Reason}")]
    private partial void LogStillFailing(string? source, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The old RabbitMQ connection could not be closed cleanly")]
    private partial void LogCloseFailed(Exception exception);

    private sealed record OpenChannel(BrokerOptions Options, IConnection Connection, IChannel Channel)
    {
        public bool CanBeUsedWith(BrokerOptions current) =>
            Connection.IsOpen && Channel.IsOpen && Options == current;
    }
}
