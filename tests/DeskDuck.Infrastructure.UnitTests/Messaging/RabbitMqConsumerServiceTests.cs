using System.Collections.Concurrent;
using System.Text;
using CommunityToolkit.Mvvm.Messaging;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Infrastructure.Messaging;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace DeskDuck.Infrastructure.UnitTests.Messaging;

public sealed class RabbitMqConsumerServiceTests : IAsyncDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly StrongReferenceMessenger _messenger = new();
    private readonly ListLogger<RabbitMqConsumerService> _logger = new();
    private readonly TestOptionsMonitor<RabbitMqOptions> _monitor =
        new(new RabbitMqOptions { Password = "password", QueueName = "queue" });

    private readonly Mock<IRabbitMqConnector> _connector = new();
    private readonly ConcurrentQueue<ShowNotificationMessage> _shown = new();
    private readonly ConcurrentQueue<RabbitMqOptions> _attempts = new();
    private readonly ConcurrentQueue<Session> _sessions = new();
    private readonly LiveOptions<RabbitMqOptions> _options;
    private readonly RabbitMqConsumerService _service;
    private Func<CancellationToken, Task>? _beforeConnecting;
    private string? _waitingMessage;

    public RabbitMqConsumerServiceTests()
    {
        _messenger.Register<ShowNotificationMessage>(this, (_, message) => _shown.Enqueue(message));

        _connector
            .Setup(c => c.ConnectAsync(
                It.IsAny<RabbitMqOptions>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<RabbitMqOptions, string, CancellationToken>(async (options, _, token) =>
            {
                _attempts.Enqueue(options);
                if (_beforeConnecting is not null)
                    await _beforeConnecting(token);

                return new Session(_sessions, _waitingMessage).Connection.Object;
            });

        _options = _monitor.ToLiveOptions();
        _service = new RabbitMqConsumerService(_options, _connector.Object, _messenger, _time, _logger);
    }

    public async ValueTask DisposeAsync()
    {
        await _service.StopAsync(CancellationToken.None);
        _service.Dispose();
        _options.Dispose();
    }

    [Fact]
    public async Task Start_ReceivesOneMessageAtATime()
    {
        Session session = await StartAsync();

        session.Channel.Verify(c => c.BasicQosAsync(0, 1, false, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(_monitor.CurrentValue, Assert.Single(_attempts));
        Assert.Empty(_shown);
    }

    // Previously messages were acknowledged immediately. Several messages replaced each other
    // within milliseconds, and only the last one could be read.
    [Fact]
    public async Task Message_IsAcknowledgedOnlyAfterItsDisplayTime()
    {
        Session session = await StartAsync();

        Task delivery = session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 7);
        Assert.Equal("Hallo", Assert.Single(_shown).Notification.DisplayText);

        _time.Advance(NotificationDisplay.Duration - TimeSpan.FromMilliseconds(1));
        session.VerifyAcknowledged(7, Times.Never());

        _time.Advance(TimeSpan.FromMilliseconds(1));
        await delivery.WaitAsync(Wait.Timeout);
        session.VerifyAcknowledged(7, Times.Once());
    }

    [Fact]
    public async Task ClosedMessage_IsAcknowledgedImmediately()
    {
        Session session = await StartAsync();
        Task delivery = session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 8);

        Assert.Single(_shown).Dismiss();

        await delivery.WaitAsync(Wait.Timeout);
        session.VerifyAcknowledged(8, Times.Once());
    }

    [Theory]
    [InlineData("{ invalid json ")]
    [InlineData("{}")]
    public async Task UnreadableMessage_IsRejectedAndNotShown(string json)
    {
        Session session = await StartAsync();

        await session.DeliverAsync(json, deliveryTag: 9);

        Assert.Empty(_shown);
        session.VerifyAcknowledged(9, Times.Never());
        session.Channel.Verify(
            c => c.BasicRejectAsync(9, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WhenShowingFails_TheMessageIsNotAcknowledged()
    {
        Session session = await StartAsync();
        _messenger.UnregisterAll(this);
        _messenger.Register<ShowNotificationMessage>(this, (_, _) => throw new InvalidOperationException("UI"));

        await session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 1);

        session.VerifyAcknowledged(1, Times.Never());
        Assert.Equal(1, _logger.Count(LogLevel.Error));
    }

    [Fact]
    public async Task Stop_AcknowledgesTheMessageThatIsBeingShown()
    {
        Session session = await StartAsync();
        Task delivery = session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 3);

        await _service.StopAsync(CancellationToken.None);
        await delivery.WaitAsync(Wait.Timeout);

        session.VerifyAcknowledged(3, Times.Once());
        session.Connection.Verify(c => c.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task Message_ThatArrivesWhileStopping_StaysInTheQueue()
    {
        Session session = await StartAsync();
        await _service.StopAsync(CancellationToken.None);

        await session.DeliverAsync("""{"text":"Zu spät"}""", deliveryTag: 4);

        Assert.Empty(_shown);
        session.VerifyAcknowledged(4, Times.Never());
        session.Channel.Verify(
            c => c.BasicRejectAsync(It.IsAny<ulong>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // Previously closing the app reported a lost connection and tried to connect again.
    [Fact]
    public async Task Stop_ReportsNoProblem()
    {
        await StartAsync();

        await _service.StopAsync(CancellationToken.None);

        Assert.Empty(_shown);
        Assert.Single(_attempts);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    // Previously the complete error was logged every five seconds.
    [Fact]
    public async Task WhenTheBrokerIsUnavailable_WarnsOnlyOnce()
    {
        _beforeConnecting = _ => throw new BrokerUnreachableException(new IOException("offline"));
        await _service.StartAsync(CancellationToken.None);

        await AdvanceUntilAsync(() => _attempts.Count >= 4, "four attempts failed");

        ShowNotificationMessage warning = Assert.Single(_shown);
        Assert.True(warning.IsPersistent);
        Assert.Equal(NotificationSeverity.Warning, warning.Notification.Severity);
        Assert.Contains("Docker Desktop", warning.Notification.DisplayText, StringComparison.Ordinal);
        Assert.Equal(1, _logger.Count(LogLevel.Warning));
    }

    [Fact]
    public async Task WhenTheLoginFails_SaysSo()
    {
        _beforeConnecting = _ => throw new BrokerUnreachableException(
            new AggregateException(new AuthenticationFailureException("refused")));

        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => !_shown.IsEmpty, "the warning was shown");

        Assert.Contains("Anmeldung", Assert.Single(_shown).Notification.DisplayText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenTheBrokerComesBack_ReportsSuccess()
    {
        _beforeConnecting = _ => _attempts.Count == 1
            ? throw new BrokerUnreachableException(new IOException("offline"))
            : Task.CompletedTask;

        await _service.StartAsync(CancellationToken.None);
        await AdvanceUntilAsync(() => _shown.Count == 2, "the success was reported");

        ShowNotificationMessage success = _shown.Last();
        Assert.False(success.IsPersistent);
        Assert.Equal(NotificationSeverity.Success, success.Notification.Severity);
    }

    // Previously the first message after an outage disappeared: "back online" replaced it within
    // milliseconds, but it was acknowledged as shown.
    [Fact]
    public async Task WhenTheBrokerComesBack_TheWaitingMessageIsShownLast()
    {
        _waitingMessage = """{"text":"Wichtig"}""";
        _beforeConnecting = _ => _attempts.Count == 1
            ? throw new BrokerUnreachableException(new IOException("offline"))
            : Task.CompletedTask;

        await _service.StartAsync(CancellationToken.None);
        await AdvanceUntilAsync(() => _shown.Count == 3, "all messages were shown");

        Assert.Contains("wieder online", _shown.ElementAt(1).Notification.DisplayText, StringComparison.Ordinal);
        Assert.Equal("Wichtig", _shown.Last().Notification.DisplayText);
    }

    // Previously only the connection was watched. If just the channel closed, no more messages ever arrived.
    [Fact]
    public async Task WhenOnlyTheChannelCloses_ConnectsAgain()
    {
        Session session = await StartAsync();

        await session.CloseChannelAsync();

        await AdvanceUntilAsync(() => _sessions.Count == 2, "a new session started");
        session.Connection.Verify(c => c.DisposeAsync(), Times.Once);
        Assert.Empty(_shown);
    }

    [Fact]
    public async Task WhenTheBrokerCancelsTheConsumer_ConnectsAgain()
    {
        Session session = await StartAsync();

        await session.Consumer.HandleBasicCancelAsync("tag");

        await AdvanceUntilAsync(() => _sessions.Count == 2, "a new session started");
        session.Connection.Verify(c => c.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task WhenTheSettingsChange_ConnectsAgainImmediately()
    {
        Session session = await StartAsync();

        _monitor.Reload(_monitor.CurrentValue with { HostName = "other" });

        await Wait.UntilAsync(() => _sessions.Count == 2, "a new session started");
        Assert.Equal("other", _attempts.Last().HostName);
        session.Connection.Verify(c => c.DisposeAsync(), Times.Once);
        Assert.Empty(_shown);
    }

    [Fact]
    public async Task WhenTheSettingsChangeWhileConnecting_TheOldAttemptEnds()
    {
        _beforeConnecting = token => _attempts.Count == 1
            ? Task.Delay(Timeout.Infinite, token)
            : Task.CompletedTask;
        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _attempts.Count == 1, "the first attempt started");

        _monitor.Reload(_monitor.CurrentValue with { HostName = "other" });

        await Wait.UntilAsync(() => _sessions.Count == 1, "the session started");
        Assert.Equal("other", _attempts.Last().HostName);
        Assert.Empty(_shown);
    }

    // Previously saving any setting reconnected to RabbitMQ.
    [Fact]
    public async Task WhenOtherSettingsChange_TheConnectionStays()
    {
        Session session = await StartAsync();

        _monitor.Reload(_monitor.CurrentValue with { });
        await Task.Delay(50);

        Assert.Single(_attempts);
        session.Connection.Verify(c => c.DisposeAsync(), Times.Never);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(4, 40)]
    [InlineData(5, 60)]
    [InlineData(int.MaxValue, 60)]
    public void RetryDelay_GrowsUpToItsLimit(int failures, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), RabbitMqConsumerService.GetRetryDelay(failures));

    private async Task<Session> StartAsync()
    {
        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(
            () => _logger.Entries.Any(entry => entry.Message.StartsWith("Receiving", StringComparison.Ordinal)),
            "the first session started");
        return Assert.Single(_sessions);
    }

    private Task AdvanceUntilAsync(Func<bool> condition, string description) => Wait.UntilAsync(
        () =>
        {
            if (condition())
                return true;

            _time.Advance(RabbitMqConsumerService.MaxRetryDelay);
            return condition();
        },
        description);

    /// <summary>A simulated connection. It registers itself once messages can be delivered.</summary>
    private sealed class Session
    {
        private IAsyncBasicConsumer? _consumer;

        public Session(ConcurrentQueue<Session> started, string? waitingMessage)
        {
            Connection
                .Setup(c => c.CreateChannelAsync(It.IsAny<CreateChannelOptions>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Channel.Object);

            Channel.SetupGet(c => c.IsOpen).Returns(true);
            Channel
                .Setup(c => c.BasicConsumeAsync(
                    "queue",
                    false,
                    It.IsAny<string>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>(),
                    It.IsAny<IDictionary<string, object?>>(),
                    It.IsAny<IAsyncBasicConsumer>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync("tag")
                .Callback((string _, bool _, string _, bool _, bool _, IDictionary<string, object?>? _,
                    IAsyncBasicConsumer consumer, CancellationToken _) =>
                {
                    _consumer = consumer;
                    started.Enqueue(this);

                    // Real brokers can do this before they confirm the subscription.
                    if (waitingMessage is not null)
                        _ = DeliverAsync(waitingMessage, deliveryTag: 1);
                });
        }

        public Mock<IConnection> Connection { get; } = new();

        public Mock<IChannel> Channel { get; } = new();

        public IAsyncBasicConsumer Consumer => _consumer!;

        public Task DeliverAsync(string json, ulong deliveryTag) => Consumer.HandleBasicDeliverAsync(
            "tag",
            deliveryTag,
            redelivered: false,
            exchange: "",
            routingKey: "queue",
            new BasicProperties(),
            Encoding.UTF8.GetBytes(json));

        public Task CloseChannelAsync() => Channel.RaiseAsync(
            c => c.ChannelShutdownAsync += null,
            Channel.Object,
            new ShutdownEventArgs(ShutdownInitiator.Peer, 406, "PRECONDITION_FAILED"));

        public void VerifyAcknowledged(ulong deliveryTag, Times times) => Channel.Verify(
            c => c.BasicAckAsync(deliveryTag, false, It.IsAny<CancellationToken>()), times);
    }
}
