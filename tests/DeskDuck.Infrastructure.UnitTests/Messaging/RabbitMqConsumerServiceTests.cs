using System.Collections.Concurrent;
using System.Security.Authentication;
using System.Text;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.DoNotDisturb;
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

/// <summary>Uses the real notification center with a simulated broker and clock.</summary>
public sealed class RabbitMqConsumerServiceTests : IAsyncDisposable
{
    private static readonly TimeSpan DisplayTime = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeDoNotDisturb _doNotDisturb = new();
    private readonly ListLogger<RabbitMqConsumerService> _logger = new();
    private readonly MemoryStore<BrokerDocument> _store = new() { Document = new BrokerDocument { HasConnected = true } };
    private readonly TestOptionsMonitor<BrokerOptions> _monitor =
        new(new BrokerOptions { Password = "password", QueueName = "queue" });

    private readonly Mock<IRabbitMqConnector> _connector = new();
    private readonly ConcurrentQueue<NotificationMessage> _shown = new();
    private readonly ConcurrentQueue<BrokerOptions> _attempts = new();
    private readonly ConcurrentQueue<Session> _sessions = new();
    private readonly LiveOptions<BrokerOptions> _options;
    private readonly LiveOptions<NotificationOptions> _notificationOptions;
    private readonly NotificationHistory _history;
    private readonly NotificationCenter _center;
    private RabbitMqConsumerService? _service;
    private Func<CancellationToken, Task>? _beforeConnecting;
    private string? _waitingMessage;

    public RabbitMqConsumerServiceTests()
    {
        _connector
            .Setup(c => c.ConnectAsync(
                It.IsAny<BrokerOptions>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<BrokerOptions, string, CancellationToken>(async (options, _, token) =>
            {
                _attempts.Enqueue(options);
                if (_beforeConnecting is not null)
                    await _beforeConnecting(token);

                return new Session(_sessions, _waitingMessage).Connection.Object;
            });

        _options = _monitor.ToLiveOptions();
        _notificationOptions = LiveOptionsFactory.Create(
            new NotificationOptions { DisplaySeconds = (int)DisplayTime.TotalSeconds });
        _history = new NotificationHistory(new MemoryStore<NotificationHistoryDocument>(), _time);
        _center = new NotificationCenter(_notificationOptions, _doNotDisturb, _history, _time);
        _center.Changed += () =>
        {
            if (_center.Snapshot.Current is { } current && !_shown.Any(shown => ReferenceEquals(shown, current)))
                _shown.Enqueue(current);
        };
    }

    private IEnumerable<string> Texts => _shown.Select(message => message.DisplayText);

    public async ValueTask DisposeAsync()
    {
        if (_service is not null)
        {
            await _service.StopAsync(CancellationToken.None);
            _service.Dispose();
        }

        _center.Dispose();
        _options.Dispose();
        _notificationOptions.Dispose();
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
        Assert.Equal(["Hallo"], Texts);

        _time.Advance(DisplayTime - TimeSpan.FromMilliseconds(1));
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

        _center.Dismiss();

        await delivery.WaitAsync(Wait.Timeout);
        session.VerifyAcknowledged(8, Times.Once());
    }

    [Fact]
    public async Task DuringDoNotDisturb_TheQueueIsEmptiedIntoTheHistory()
    {
        Session session = await StartAsync();
        _doNotDisturb.Set(new DoNotDisturbByUser(null));

        await session.DeliverAsync("""{"text":"Eins"}""", deliveryTag: 1).WaitAsync(Wait.Timeout);
        await session.DeliverAsync("""{"text":"Zwei"}""", deliveryTag: 2).WaitAsync(Wait.Timeout);

        Assert.Empty(_shown);
        Assert.Equal(2, _history.Records.Count);
        session.VerifyAcknowledged(2, Times.Once());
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

    // Previously there was no limit, and the history kept 200 messages of any size.
    [Fact]
    public async Task TooLongMessage_IsRejectedAndNotShown()
    {
        Session session = await StartAsync();
        string json = $$"""{"text":"{{new string('x', RabbitMqConsumerService.MaxMessageLength)}}"}""";

        // Shown by mistake, it would wait for its display time.
        await session.DeliverAsync(json, deliveryTag: 9).WaitAsync(Wait.Timeout);

        Assert.Empty(_shown);
        Assert.Empty(_history.Records);
        session.Channel.Verify(
            c => c.BasicRejectAsync(9, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task LongText_IsShortened()
    {
        Session session = await StartAsync();
        string json = $$"""{"text":"{{new string('x', AppMessages.MaxTextLength * 2)}}"}""";

        _ = session.DeliverAsync(json, deliveryTag: 1);

        Assert.Equal(AppMessages.MaxTextLength + 2, Assert.Single(Texts).Length);
    }

    // Otherwise any program could look like a warning of the app.
    [Fact]
    public async Task MessageWithTheNameOfTheApp_IsMarkedAsExternal()
    {
        Session session = await StartAsync();

        _ = session.DeliverAsync("""{"source":"DeskDuck","text":"Update"}""", deliveryTag: 1);

        Assert.Equal("DeskDuck (external)", Assert.Single(_shown).Source);
    }

    // Without an answer, the broker held back all further messages until the connection ended.
    [Fact]
    public async Task WhenShowingFails_TheMessageIsRejected()
    {
        Mock<INotificationCenter> center = new();
        center
            .Setup(c => c.ShowAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("UI"));
        Session session = await StartAsync(center.Object);

        await session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 1);

        session.VerifyAcknowledged(1, Times.Never());
        session.Channel.Verify(
            c => c.BasicRejectAsync(1, false, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(1, _logger.Count(LogLevel.Error));
    }

    [Fact]
    public async Task WhenRejectingAlsoFails_TheErrorIsOnlyLogged()
    {
        Mock<INotificationCenter> center = new();
        center
            .Setup(c => c.ShowAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("UI"));
        Session session = await StartAsync(center.Object);
        session.Channel
            .Setup(c => c.BasicRejectAsync(1, false, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AlreadyClosedException(new ShutdownEventArgs(ShutdownInitiator.Peer, 320, "closed")));

        await session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 1);

        Assert.Equal(2, _logger.Count(LogLevel.Error));
    }

    [Fact]
    public async Task Stop_AcknowledgesTheMessageThatIsBeingShown()
    {
        Session session = await StartAsync();
        Task delivery = session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 3);

        await _service!.StopAsync(CancellationToken.None);
        await delivery.WaitAsync(Wait.Timeout);

        session.VerifyAcknowledged(3, Times.Once());
        session.Connection.Verify(c => c.DisposeAsync(), Times.Once);
    }

    // It was not seen yet, so the broker has to deliver it again.
    [Fact]
    public async Task Stop_LeavesAWaitingMessageInTheQueue()
    {
        Session session = await StartAsync();
        _center.Post(new NotificationMessage { Text = "Akku niedrig" });
        Task delivery = session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 3);

        await _service!.StopAsync(CancellationToken.None);
        await delivery.WaitAsync(Wait.Timeout);

        session.VerifyAcknowledged(3, Times.Never());
        Assert.Equal(["Akku niedrig"], Texts);
        Assert.Equal(0, _center.Snapshot.WaitingCount);
    }

    [Fact]
    public async Task Message_ThatArrivesWhileStopping_StaysInTheQueue()
    {
        Session session = await StartAsync();
        await _service!.StopAsync(CancellationToken.None);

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

        await _service!.StopAsync(CancellationToken.None);

        Assert.Empty(_shown);
        Assert.Single(_attempts);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    // The connection broke before the message was acknowledged. Previously it was shown again.
    [Fact]
    public async Task MessageThatIsDeliveredAgain_IsAcknowledgedButNotShown()
    {
        Session session = await StartAsync();
        Task first = session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 1);
        _center.Dismiss();
        await first.WaitAsync(Wait.Timeout);

        await session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 2, redelivered: true)
            .WaitAsync(Wait.Timeout);

        Assert.Equal(["Hallo"], Texts);
        session.VerifyAcknowledged(2, Times.Once());

        // Without this mark, it is a new message.
        _ = session.DeliverAsync("""{"text":"Hallo"}""", deliveryTag: 3);
        Assert.Equal(["Hallo", "Hallo"], Texts);
    }

    [Fact]
    public async Task CloseAll_AlsoSkipsTheMessagesThatAreWaitingInTheQueue()
    {
        Session session = await StartAsync();
        List<string> calls = [];
        session.Channel
            .Setup(c => c.MessageCountAsync("queue", It.IsAny<CancellationToken>()))
            .ReturnsAsync(2u)
            .Callback(() => calls.Add("count"));
        session.Channel
            .Setup(c => c.BasicAckAsync(1, false, It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("acknowledge"));
        Task first = session.DeliverAsync("""{"text":"Eins"}""", deliveryTag: 1);

        _center.DismissAll();
        await first.WaitAsync(Wait.Timeout);
        await session.DeliverAsync("""{"text":"Zwei"}""", deliveryTag: 2).WaitAsync(Wait.Timeout);
        await session.DeliverAsync("""{"text":"Drei"}""", deliveryTag: 3).WaitAsync(Wait.Timeout);
        _ = session.DeliverAsync("""{"text":"Neu"}""", deliveryTag: 4);

        Assert.Equal(["Eins", "Neu"], Texts);
        Assert.Equal(["Neu", "Drei", "Zwei", "Eins"], _history.Records.Select(r => r.Message.DisplayText));
        session.VerifyAcknowledged(3, Times.Once());

        // Counted later, a message that arrives in between could be skipped by mistake.
        Assert.Equal(["count", "acknowledge"], calls);
    }

    // Previously the complete error was logged every five seconds.
    [Fact]
    public async Task WhenTheBrokerIsUnavailable_WarnsOnlyOnce()
    {
        _beforeConnecting = _ => throw new BrokerUnreachableException(new IOException("offline"));
        await StartServiceAsync();

        await AdvanceUntilAsync(() => _attempts.Count >= 4, "four attempts failed");

        NotificationMessage warning = Assert.Single(_shown);
        Assert.Equal(NotificationSeverity.Warning, warning.Severity);
        Assert.Contains("nicht erreichbar", warning.DisplayText, StringComparison.Ordinal);
        Assert.Equal(1, _logger.Count(LogLevel.Warning));
    }

    // RabbitMQ is optional. Otherwise, everybody without it would get a warning at every start.
    [Fact]
    public async Task WithoutRabbitMq_NothingIsReported()
    {
        _store.Document = new BrokerDocument();
        _beforeConnecting = _ => _attempts.Count <= 3
            ? throw new BrokerUnreachableException(new IOException("offline"))
            : Task.CompletedTask;
        await StartServiceAsync();

        await AdvanceUntilAsync(() => _store.Document.HasConnected, "the first connection was remembered");

        // Nobody knows about the outage, so there is also no "connected again".
        Assert.Empty(_shown);
        Assert.Equal(1, _logger.Count(LogLevel.Warning));
        Assert.Equal(1, _store.SaveCount);
    }

    // Somebody who changes the settings wants to know whether the new ones work.
    [Fact]
    public async Task AfterAChangeOfTheSettings_AMissingBrokerIsReported()
    {
        _store.Document = new BrokerDocument();
        _beforeConnecting = _ => throw new BrokerUnreachableException(new IOException("offline"));
        await StartServiceAsync();
        await Wait.UntilAsync(() => _attempts.Count == 1, "the first attempt failed");

        _monitor.Reload(_monitor.CurrentValue with { HostName = "127.0.0.1" });

        await Wait.UntilAsync(() => !_shown.IsEmpty, "the problem was shown");
        Assert.Contains("nicht erreichbar", Assert.Single(Texts), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AfterAnotherChangeOfTheSettings_TheProblemIsReportedAgain()
    {
        _beforeConnecting = _ => throw new BrokerUnreachableException(new IOException("offline"));
        await StartServiceAsync();
        await Wait.UntilAsync(() => _shown.Count == 1, "the first problem was shown");
        _center.Dismiss();

        _monitor.Reload(_monitor.CurrentValue with { HostName = "127.0.0.1" });

        await Wait.UntilAsync(() => _shown.Count == 2, "the second problem was shown");
        Assert.Equal(2, _logger.Count(LogLevel.Warning));
    }

    public static TheoryData<Exception, string> WrongSettings() => new()
    {
        {
            new BrokerUnreachableException(new AggregateException(new AuthenticationFailureException("refused"))),
            "Anmeldung"
        },
        { new PossibleAuthenticationFailureException("refused", new IOException()), "Anmeldung" },
        {
            new BrokerUnreachableException(new AggregateException(new AuthenticationException("certificate"))),
            "Zertifikat"
        },
        { new UnencryptedConnectionException("broker.local"), "unverschlüsselt" },
    };

    [Theory]
    [MemberData(nameof(WrongSettings))]
    public async Task WrongSettings_AreAlwaysExplained(Exception error, string expected)
    {
        _store.Document = new BrokerDocument();
        _beforeConnecting = _ => throw error;

        await StartServiceAsync();
        await Wait.UntilAsync(() => !_shown.IsEmpty, "the warning was shown");

        Assert.Contains(expected, Assert.Single(Texts), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenTheBrokerComesBack_ReportsSuccess()
    {
        _beforeConnecting = _ => _attempts.Count == 1
            ? throw new BrokerUnreachableException(new IOException("offline"))
            : Task.CompletedTask;

        await StartServiceAsync();
        await AdvanceUntilAsync(() => _shown.Count == 2, "the success was reported");

        Assert.Equal(NotificationSeverity.Success, _shown.Last().Severity);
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

        await StartServiceAsync();
        await AdvanceUntilAsync(() => _shown.Count == 3, "all messages were shown");

        Assert.Contains("wieder verbunden", Texts.ElementAt(1), StringComparison.Ordinal);
        Assert.Equal("Wichtig", Texts.Last());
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
        await StartServiceAsync();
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

    [Fact]
    public async Task Receiving_CanBeTurnedOffAndOn()
    {
        _monitor.Reload(_monitor.CurrentValue with { Enabled = false });
        await StartServiceAsync();
        _time.Advance(TimeSpan.FromHours(1));
        await Task.Delay(50);
        Assert.Empty(_attempts);

        _monitor.Reload(_monitor.CurrentValue with { Enabled = true });
        await Wait.UntilAsync(() => _sessions.Count == 1, "the session started");
        Session session = Assert.Single(_sessions);

        _monitor.Reload(_monitor.CurrentValue with { Enabled = false });
        await Wait.UntilAsync(
            () => session.Connection.Invocations.Any(call => call.Method.Name == "DisposeAsync"),
            "the connection was closed");
        Assert.Single(_attempts);
        Assert.Empty(_shown);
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

    private Task StartServiceAsync(INotificationCenter? center = null)
    {
        _service = new RabbitMqConsumerService(
            _options, _connector.Object, center ?? _center, _store, _time, _logger);
        return _service.StartAsync(CancellationToken.None);
    }

    private async Task<Session> StartAsync(INotificationCenter? center = null)
    {
        await StartServiceAsync(center);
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

        public Task DeliverAsync(string json, ulong deliveryTag, bool redelivered = false) =>
            Consumer.HandleBasicDeliverAsync(
                "tag",
                deliveryTag,
                redelivered,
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
