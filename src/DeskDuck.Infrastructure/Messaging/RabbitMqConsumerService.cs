using System.Security.Authentication;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>
/// Receives notifications from other programs through RabbitMQ and passes them on to the
/// notification center, one after the other.
/// </summary>
/// <remarks>
/// <para>
/// A message is acknowledged only after it was shown or closed. Together with a prefetch count of
/// 1, all other messages stay safely in the queue until then.
/// </para>
/// <para>
/// Delivery is "at least once": if the connection breaks while a message is shown, the broker
/// delivers it again. It is recognized and not shown twice. Messages that cannot be read are
/// rejected. They are discarded, or moved to a dead-letter queue if a broker policy defines one.
/// </para>
/// <para>
/// RabbitMQ is optional. The user only hears about a missing broker after it has worked before
/// or after the settings were changed. Otherwise, everybody without RabbitMQ would get this
/// warning at every start. Wrong settings, for example a wrong password, are always reported.
/// </para>
/// </remarks>
internal sealed partial class RabbitMqConsumerService(
    LiveOptions<BrokerOptions> options,
    IRabbitMqConnector connector,
    INotificationCenter notifications,
    IDocumentStore<BrokerDocument> store,
    TimeProvider timeProvider,
    ILogger<RabbitMqConsumerService> logger) : BackgroundService
{
    /// <summary>The wait before the first new connection attempt. It doubles after each failure.</summary>
    internal static readonly TimeSpan MinRetryDelay = TimeSpan.FromSeconds(5);

    /// <summary>The longest wait between two connection attempts.</summary>
    internal static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(60);

    /// <summary>The longest message in bytes. Longer ones are rejected.</summary>
    internal const int MaxMessageLength = 64 * 1024;

    private const string ClientName = "DeskDuck consumer";

    private readonly ILogger _logger = logger;
    private readonly RecentMessages _recent = new();
    private BrokerOptions? _lastOptions;
    private bool _hasConnected;
    private bool _isInUse;
    private bool _isOffline;
    private bool _doesUserKnow;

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
        _hasConnected = _isInUse = store.Load().HasConnected;

        while (!stoppingToken.IsCancellationRequested)
        {
            OptionsSnapshot<BrokerOptions> snapshot = options.Capture();
            NoticeChange(snapshot.Value);

            if (!snapshot.Value.Enabled)
            {
                failures = 0;
                _doesUserKnow = false;
                await snapshot.WaitForChangeAsync(Timeout.InfiniteTimeSpan, timeProvider, stoppingToken);
                continue;
            }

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
        BrokerOptions current,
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

        // The broker can deliver a waiting message before the subscription is confirmed. It has to
        // wait, so "connected again" comes first.
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Session session = new(channel, current.QueueName, started.Task, display.Token);
        Task currentDelivery = Task.CompletedTask;

        AsyncEventingBasicConsumer consumer = new(channel);
        consumer.ReceivedAsync += (_, delivery) =>
        {
            Task handling = HandleDeliveryAsync(session, delivery);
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
            // Let the current message be acknowledged before the channel closes, if it was shown.
            await display.CancelAsync();
            await Volatile.Read(ref currentDelivery);
        }
    }

    /// <summary>
    /// Shows one message, waits until it was seen and acknowledges it. Never throws.
    /// </summary>
    private async Task HandleDeliveryAsync(Session session, BasicDeliverEventArgs delivery)
    {
        try
        {
            await session.Started.WaitAsync(session.DisplayToken);
            session.DisplayToken.ThrowIfCancellationRequested();

            // Previously there was no limit, and the history kept 200 messages of any size. A
            // notification is never this long; the command line sends at most 64 KB as well.
            if (delivery.Body.Length > MaxMessageLength
                || !NotificationSerializer.TryDeserialize(delivery.Body.Span, out NotificationMessage? message))
            {
                LogUnreadableMessage(delivery.DeliveryTag);
                await session.Channel.BasicRejectAsync(
                    delivery.DeliveryTag, requeue: false, CancellationToken.None);
                return;
            }

            await ShowAsync(session, delivery, AppMessages.FromOtherProgram(message));

            if (session.Channel.IsOpen)
            {
                await session.Channel.BasicAckAsync(
                    delivery.DeliveryTag, multiple: false, CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (session.DisplayToken.IsCancellationRequested)
        {
            // The session is ending and the message was not visible yet. Without an
            // acknowledgement the broker delivers it again later.
        }
#pragma warning disable CA1031 // An exception here would reach the RabbitMQ library.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogDeliveryFailed(ex, delivery.DeliveryTag);

            // Without an answer, the broker holds back every further message until the connection
            // ends, because only one may be open. Previously the messages stopped for up to 30
            // minutes, and the same one could block them again afterwards.
            await TryRejectAsync(session, delivery);
        }
    }

    private async Task TryRejectAsync(Session session, BasicDeliverEventArgs delivery)
    {
        try
        {
            if (session.Channel.IsOpen)
                await session.Channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, CancellationToken.None);
        }
#pragma warning disable CA1031 // The connection is already broken; the broker delivers the message again later.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogDeliveryFailed(ex, delivery.DeliveryTag);
        }
    }

    private async Task ShowAsync(Session session, BasicDeliverEventArgs delivery, NotificationMessage message)
    {
        if (_recent.Contains(delivery, message))
        {
            LogDuplicate(delivery.DeliveryTag);
            return;
        }

        if (session.MessagesToSkip > 0)
        {
            session.MessagesToSkip--;
            notifications.Skip(message);
        }
        else if (await notifications.ShowAsync(message, session.DisplayToken) == NotificationResult.AllDismissed)
        {
            // "Close all" also means the messages that are still waiting in the queue. They are
            // counted before this one is acknowledged, so none of them can arrive in between.
            session.MessagesToSkip = await session.Channel.MessageCountAsync(
                session.QueueName, session.DisplayToken);
        }

        _recent.Add(delivery, message);
    }

    /// <summary>Somebody who changes the settings wants to know whether the new ones work.</summary>
    private void NoticeChange(BrokerOptions current)
    {
        if (_lastOptions is not null && _lastOptions != current)
        {
            _isInUse = true;
            _isOffline = false;
        }

        _lastOptions = current;
    }

    private void ReportOnline()
    {
        _isOffline = false;
        _isInUse = true;
        if (!_hasConnected)
        {
            _hasConnected = true;
            store.Save(new BrokerDocument { HasConnected = true });
        }

        if (!_doesUserKnow)
            return;

        _doesUserKnow = false;
        notifications.Post(AppMessages.Create(Strings.BrokerOnline, NotificationSeverity.Success));
    }

    private void ReportOffline(Exception exception)
    {
        // Only once per outage, not at every attempt.
        if (_isOffline)
        {
            LogStillOffline(exception.Message);
            return;
        }

        _isOffline = true;
        LogOffline(exception);

        if ((FindWrongSetting(exception) ?? (_isInUse ? Strings.BrokerOffline : null)) is { } text)
        {
            _doesUserKnow = true;
            notifications.Post(AppMessages.Create(text, NotificationSeverity.Warning));
        }
    }

    /// <summary>
    /// Explains problems that only another setting can solve. The library wraps the actual
    /// reason, sometimes in several layers.
    /// </summary>
    private static string? FindWrongSetting(Exception exception)
    {
        if (Contains<UnencryptedConnectionException>(exception))
            return Strings.BrokerUnencrypted;

        if (Contains<AuthenticationException>(exception))
            return Strings.BrokerCertificate;

        return Contains<AuthenticationFailureException>(exception)
            || Contains<PossibleAuthenticationFailureException>(exception)
                ? Strings.BrokerLoginFailed
                : null;
    }

    private static bool Contains<TException>(Exception? exception)
        where TException : Exception => exception switch
        {
            null => false,
            TException => true,
            AggregateException aggregate => aggregate.InnerExceptions.Any(Contains<TException>),
            _ => Contains<TException>(exception.InnerException),
        };

    [LoggerMessage(Level = LogLevel.Information, Message = "Receiving notifications: {Options}")]
    private partial void LogConnected(BrokerOptions options);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The RabbitMQ session ended and is started again: {Reason}")]
    private partial void LogDisconnected(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "RabbitMQ is not available; trying again in the background")]
    private partial void LogOffline(Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "RabbitMQ is still not available: {Reason}")]
    private partial void LogStillOffline(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected message {DeliveryTag}: it is too long, cannot be read or has no content")]
    private partial void LogUnreadableMessage(ulong deliveryTag);

    [LoggerMessage(Level = LogLevel.Information, Message = "Message {DeliveryTag} was already shown and is not shown again")]
    private partial void LogDuplicate(ulong deliveryTag);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {DeliveryTag} could not be processed")]
    private partial void LogDeliveryFailed(Exception exception, ulong deliveryTag);

    /// <summary>The state of one connection. Messages are handled one after the other.</summary>
    private sealed class Session(
        IChannel channel,
        string queueName,
        Task started,
        CancellationToken displayToken)
    {
        public IChannel Channel { get; } = channel;

        public string QueueName { get; } = queueName;

        public Task Started { get; } = started;

        public CancellationToken DisplayToken { get; } = displayToken;

        /// <summary>How many of the next messages only go to the history.</summary>
        public uint MessagesToSkip { get; set; }
    }
}

/// <summary>What the app knows about RabbitMQ from earlier starts.</summary>
internal sealed class BrokerDocument
{
    /// <summary>Gets a value indicating whether there was a connection before.</summary>
    public bool HasConnected { get; init; }
}
