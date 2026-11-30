using CommunityToolkit.Mvvm.Messaging;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>
/// Receives notifications from RabbitMQ and shows them one after the other.
/// </summary>
/// <remarks>
/// <para>
/// A message is acknowledged only after its display time, or when the user closes it. Together
/// with a prefetch count of 1, the next message stays in the queue until then and cannot replace
/// the current one early.
/// </para>
/// <para>
/// Delivery is "at least once": if the connection breaks while a message is shown, the broker
/// delivers it again. Messages that cannot be read are rejected. They are discarded, or moved
/// to a dead-letter queue if a broker policy defines one.
/// </para>
/// </remarks>
internal sealed partial class RabbitMqConsumerService(
    LiveOptions<RabbitMqOptions> options,
    IRabbitMqConnector connector,
    IMessenger messenger,
    TimeProvider timeProvider,
    ILogger<RabbitMqConsumerService> logger) : BackgroundService
{
    /// <summary>The wait before the first new connection attempt. It doubles after each failure.</summary>
    internal static readonly TimeSpan MinRetryDelay = TimeSpan.FromSeconds(5);

    /// <summary>The longest wait between two connection attempts.</summary>
    internal static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(60);

    private const string ClientName = "DeskDuck consumer";
    private const string SystemSource = "System";

    private readonly ILogger _logger = logger;
    private bool _isOffline;

    /// <summary>Returns the wait after a number of failed attempts in a row.</summary>
    /// <param name="failures">The number of failures.</param>
    internal static TimeSpan GetRetryDelay(int failures)
    {
        double factor = Math.Pow(2, Math.Clamp(failures - 1, 0, 10));
        return TimeSpan.FromTicks(Math.Min((long)(MinRetryDelay.Ticks * factor), MaxRetryDelay.Ticks));
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        int failures = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            OptionsSnapshot<RabbitMqOptions> snapshot = options.Capture();
            using CancellationTokenSource session = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

            Task<string> running = ReceiveUntilDisconnectedAsync(snapshot.Value, session.Token);
            await Task.WhenAny(running, snapshot.Changed);

            // New connection settings end the current session, even while it is still connecting.
            if (!running.IsCompleted)
                await session.CancelAsync();

            try
            {
                string reason = await running;
                failures = 0;
                LogDisconnected(reason);
            }
            catch (OperationCanceledException) when (session.IsCancellationRequested)
            {
                failures = 0;
                continue;
            }
#pragma warning disable CA1031 // Whatever the reason, the service has to keep trying to reconnect.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                failures++;
                ReportOffline(ex);
            }

            await snapshot.WaitForChangeAsync(GetRetryDelay(failures), timeProvider, stoppingToken);
        }
    }

    /// <summary>Connects and receives messages until the connection, channel or consumer ends.</summary>
    /// <returns>The reason why it ended.</returns>
    private async Task<string> ReceiveUntilDisconnectedAsync(
        RabbitMqOptions current,
        CancellationToken cancellationToken)
    {
        await using IConnection connection = await connector.ConnectAsync(current, ClientName, cancellationToken);
        await using IChannel channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await NotificationQueue.DeclareAsync(channel, current.QueueName, cancellationToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken);

        // A channel can close, or the broker can cancel the consumer, while the connection stays
        // open. Watching only the connection would leave the app waiting for messages forever.
        TaskCompletionSource<string> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, args) =>
        {
            ended.TrySetResult(args.ReplyText);
            return Task.CompletedTask;
        };

        using CancellationTokenSource display = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationToken displayToken = display.Token;
        Task currentDelivery = Task.CompletedTask;

        // The broker can deliver a waiting message before the subscription is confirmed. That
        // message has to wait, or "back online" would replace it right away.
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        AsyncEventingBasicConsumer consumer = new(channel);
        consumer.ReceivedAsync += (_, delivery) =>
        {
            Task handling = HandleDeliveryAsync(channel, delivery, started.Task, displayToken);
            Volatile.Write(ref currentDelivery, handling);
            return handling;
        };
        consumer.UnregisteredAsync += (_, _) =>
        {
            ended.TrySetResult("The broker canceled the consumer");
            return Task.CompletedTask;
        };

        try
        {
            await channel.BasicConsumeAsync(
                current.QueueName, autoAck: false, consumer, cancellationToken);

            ReportOnline();
            started.SetResult();
            LogConnected(current);
            return await ended.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            // End the display time and let the current message be acknowledged before the channel closes.
            await display.CancelAsync();
            await Volatile.Read(ref currentDelivery);
        }
    }

    /// <summary>
    /// Shows one message, waits until it was seen and acknowledges it. Never throws.
    /// </summary>
    private async Task HandleDeliveryAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        Task started,
        CancellationToken displayToken)
    {
        try
        {
            await started.WaitAsync(displayToken);
            displayToken.ThrowIfCancellationRequested();

            if (!NotificationSerializer.TryDeserialize(delivery.Body.Span, out NotificationMessage? message))
            {
                LogUnreadableMessage(delivery.DeliveryTag);
                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, CancellationToken.None);
                return;
            }

            // If the session ends during this wait, the message has already been shown.
            ShowNotificationMessage notification = new(message);
            messenger.Send(notification);
            await notification.Dismissed.WaitAtMostAsync(
                NotificationDisplay.Duration, timeProvider, displayToken);

            if (channel.IsOpen)
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
        }
        catch (OperationCanceledException) when (displayToken.IsCancellationRequested)
        {
            // The session is ending and nobody would see the message. Without an acknowledgement
            // the broker delivers it again later.
        }
#pragma warning disable CA1031 // An exception here would reach the RabbitMQ library; the broker redelivers.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogDeliveryFailed(ex, delivery.DeliveryTag);
        }
    }

    private void ReportOnline()
    {
        if (!_isOffline)
            return;

        _isOffline = false;
        messenger.Send(new ShowNotificationMessage(new NotificationMessage
        {
            Source = SystemSource,
            Severity = NotificationSeverity.Success,
            Text = "RabbitMQ ist wieder online! Die Ente ist einsatzbereit.",
        }));
    }

    private void ReportOffline(Exception exception)
    {
        // Full details and a notification only once per outage, not at every attempt.
        if (_isOffline)
        {
            LogStillOffline(exception.Message);
            return;
        }

        _isOffline = true;
        LogOffline(exception);
        messenger.Send(new ShowNotificationMessage(
            new NotificationMessage
            {
                Source = SystemSource,
                Severity = NotificationSeverity.Warning,
                Text = IsLoginFailure(exception)
                    ? "Anmeldung bei RabbitMQ fehlgeschlagen. Bitte prüfe Benutzername und Passwort."
                    : "Keine Verbindung zu RabbitMQ. Bitte stelle sicher, dass Docker Desktop läuft und der Container aktiv ist.",
            },
            isPersistent: true));
    }

    /// <summary>The library wraps the actual reason, sometimes in several layers.</summary>
    private static bool IsLoginFailure(Exception? exception) => exception switch
    {
        null => false,
        AuthenticationFailureException or PossibleAuthenticationFailureException => true,
        AggregateException aggregate => aggregate.InnerExceptions.Any(IsLoginFailure),
        _ => IsLoginFailure(exception.InnerException),
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Receiving notifications: {Options}")]
    private partial void LogConnected(RabbitMqOptions options);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The RabbitMQ session ended and is started again: {Reason}")]
    private partial void LogDisconnected(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "RabbitMQ is not available; trying again in the background")]
    private partial void LogOffline(Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "RabbitMQ is still not available: {Reason}")]
    private partial void LogStillOffline(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected message {DeliveryTag}: it cannot be read or has no content")]
    private partial void LogUnreadableMessage(ulong deliveryTag);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {DeliveryTag} could not be processed")]
    private partial void LogDeliveryFailed(Exception exception, ulong deliveryTag);
}
