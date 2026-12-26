using System.Collections.Concurrent;
using System.CommandLine;
using System.Text;
using System.Text.Json;
using DeskDuck.Cli;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.Messaging;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;
using RabbitMQ.Client;

namespace DeskDuck.IntegrationTests;

/// <summary>Uses the real notification center with a real broker. Only the clock is simulated.</summary>
public sealed class RabbitMqTests : IClassFixture<RabbitMqFixture>, IAsyncLifetime
{
    private static readonly TimeSpan DisplayTime = TimeSpan.FromSeconds(30);

    private readonly FakeTimeProvider _time = new();
    private readonly ConcurrentQueue<NotificationMessage> _shown = new();
    private readonly RabbitMqConnector _connector = new();
    private readonly RabbitMqFixture _fixture;
    private readonly BrokerOptions _settings;
    private readonly LiveOptions<BrokerOptions> _options;
    private readonly LiveOptions<NotificationOptions> _notificationOptions;
    private readonly NotificationHistory _history;
    private readonly NotificationCenter _center;
    private readonly RabbitMqNotificationPublisher _publisher;
    private RabbitMqConsumerService? _consumer;

    // A separate connection, so the tests do not check the code with itself.
    private IConnection? _connection;
    private IChannel? _channel;

    public RabbitMqTests(RabbitMqFixture fixture)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        _fixture = fixture;
        _settings = fixture.CreateOptions();
        _options = LiveOptionsFactory.Create(_settings);
        _publisher = new RabbitMqNotificationPublisher(
            _options, _connector, TimeProvider.System, new ListLogger<RabbitMqNotificationPublisher>());

        _notificationOptions = LiveOptionsFactory.Create(
            new NotificationOptions { DisplaySeconds = (int)DisplayTime.TotalSeconds });
        _history = new NotificationHistory(new MemoryStore<NotificationHistoryDocument>(), _time);
        _center = new NotificationCenter(_notificationOptions, new FakeDoNotDisturb(), _history, _time);
        _center.Changed += () =>
        {
            if (_center.Snapshot.Current is { } current && !_shown.Any(shown => ReferenceEquals(shown, current)))
                _shown.Enqueue(current);
        };
    }

    private IChannel Channel => _channel!;

    public async ValueTask InitializeAsync() => await ConnectAsync();

    public async ValueTask DisposeAsync()
    {
        await StopConsumerAsync();
        await _publisher.DisposeAsync();
        _center.Dispose();
        _options.Dispose();
        _notificationOptions.Dispose();
        await DisconnectAsync();
    }

    [Fact]
    public async Task PublishedMessage_ArrivesInTheQueue()
    {
        Assert.True(await _publisher.PublishAsync(new NotificationMessage
        {
            Source = "Test",
            Severity = NotificationSeverity.Warning,
            Text = "Übergröße 🦆",
        }));

        BasicGetResult? result = await Channel.BasicGetAsync(_settings.QueueName, autoAck: true);
        Assert.NotNull(result);
        Assert.Equal(
            "application/json", result.BasicProperties.ContentType);
        Assert.Equal(DeliveryModes.Persistent, result.BasicProperties.DeliveryMode);
        Assert.True(NotificationSerializer.TryDeserialize(result.Body.Span, out NotificationMessage? message));
        Assert.Equal("Übergröße 🦆", message.Text);
    }

    // Without confirmations, this message would be lost although publishing reports success.
    [Fact]
    public async Task Publish_WhenTheQueueWasDeleted_IsReportedAndRepairedNextTime()
    {
        NotificationMessage message = new() { Text = "Hallo" };
        Assert.True(await _publisher.PublishAsync(message));
        await Channel.QueueDeleteAsync(_settings.QueueName);

        Assert.False(await _publisher.PublishAsync(message));
        Assert.True(await _publisher.PublishAsync(message));
    }

    [Fact]
    public async Task Messages_AreShownOneAfterTheOther()
    {
        await StartConsumerAsync();
        await PublishTextsAsync("Erste", "Zweite");
        await WaitForTextsAsync("Erste");

        // Enough time for the second message to arrive if it were not held back.
        await Task.Delay(500);
        Assert.Single(_shown);

        _time.Advance(DisplayTime);
        await WaitForTextsAsync("Erste", "Zweite");
    }

    // The clock stands still here, so only closing the first message can bring up the second one.
    [Fact]
    public async Task ClosedMessage_MakesRoomForTheNextOne()
    {
        await StartConsumerAsync();
        await PublishTextsAsync("Erste", "Zweite");
        await WaitForTextsAsync("Erste");

        _center.Dismiss();

        await WaitForTextsAsync("Erste", "Zweite");
    }

    // After a long break, nobody wants to close each message of the last days one by one.
    [Fact]
    public async Task CloseAll_AlsoEmptiesTheQueue()
    {
        await PublishTextsAsync("Erste", "Zweite", "Dritte");
        await StartConsumerAsync();
        await WaitForTextsAsync("Erste");

        _center.DismissAll();
        await Wait.UntilAsync(() => _history.Records.Count == 3, "all messages are in the history");
        await PublishTextsAsync("Neu");

        await WaitForTextsAsync("Erste", "Neu");
        Assert.Equal(
            ["Neu", "Dritte", "Zweite", "Erste"], _history.Records.Select(record => record.Message.DisplayText));
    }

    // Previously a message was shown twice when the connection broke while it was visible.
    [Fact]
    public async Task WhenTheConnectionBreaks_AVisibleMessageIsNotShownAgain()
    {
        await StartConsumerAsync();
        await PublishTextsAsync("Erste");
        await WaitForTextsAsync("Erste");

        await _fixture.CloseAllConnectionsAsync();
        await ConnectAsync();
        await Wait.UntilAsync(
            () =>
            {
                _time.Advance(RabbitMqConsumerService.MinRetryDelay);
                return IsConsumerConnected();
            },
            "the consumer is connected again");
        await PublishTextsAsync("Zweite");

        await Wait.UntilAsync(
            () =>
            {
                _time.Advance(TimeSpan.FromSeconds(1));
                return _shown.Any(message => message.DisplayText == "Zweite");
            },
            "the second message was shown");
        Assert.Single(_shown, message => message.DisplayText == "Erste");
    }

    [Fact]
    public async Task UnreadableMessage_DoesNotBlockTheNextOne()
    {
        await StartConsumerAsync();
        await Channel.BasicPublishAsync("", _settings.QueueName, Encoding.UTF8.GetBytes("{ invalid json "));
        await PublishTextsAsync("Danach");

        await WaitForTextsAsync("Danach");
        await StopConsumerAsync();

        Assert.Equal(0u, await Channel.MessageCountAsync(_settings.QueueName));
    }

    [Fact]
    public async Task Stop_AcknowledgesTheShownMessageAndKeepsTheOthers()
    {
        await StartConsumerAsync();
        await PublishTextsAsync("Wird gezeigt", "Wartet");
        await WaitForTextsAsync("Wird gezeigt");

        await StopConsumerAsync();

        Assert.Equal(1u, await Channel.MessageCountAsync(_settings.QueueName));
        BasicGetResult? waiting = await Channel.BasicGetAsync(_settings.QueueName, autoAck: true);
        Assert.Contains("Wartet", Encoding.UTF8.GetString(waiting!.Body.Span), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenTheQueueIsDeleted_TheConsumerRecovers()
    {
        await StartConsumerAsync();
        await Channel.QueueDeleteAsync(_settings.QueueName);

        await Wait.UntilAsync(
            () =>
            {
                _time.Advance(RabbitMqConsumerService.MinRetryDelay);
                return IsConsumerConnected();
            },
            "the consumer created the queue again");
        await PublishTextsAsync("Wieder da");

        await WaitForTextsAsync("Wieder da");
    }

    [Fact]
    public async Task EncryptedConnection_SendsAndReceives()
    {
        using LiveOptions<BrokerOptions> encrypted = LiveOptionsFactory.Create(_fixture.Encrypt(_settings));
        await using RabbitMqNotificationPublisher publisher = new(
            encrypted, _connector, TimeProvider.System, new ListLogger<RabbitMqNotificationPublisher>());
        await StartConsumerAsync(encrypted);

        Assert.True(await publisher.PublishAsync(new NotificationMessage { Text = "Verschlüsselt" }));

        await WaitForTextsAsync("Verschlüsselt");
    }

    // The command line reads the same settings as the app.
    [Fact]
    public async Task CommandLine_SendsWithTheSettingsOfTheApp()
    {
        string folder = Directory.CreateTempSubdirectory("deskduck-cli-").FullName;
        AppPaths paths = AppPaths.Create(AppContext.BaseDirectory, folder);
        await File.WriteAllTextAsync(
            paths.UserSettingsFile,
            JsonSerializer.Serialize(new Dictionary<string, object> { ["RabbitMQ"] = _fixture.Encrypt(_settings) }));
        await StartConsumerAsync();

        int exitCode = await DeskDuckCommand.Create(paths)
            .Parse(["notify", "Von der Kommandozeile", "--rabbitmq"])
            .InvokeAsync(new InvocationConfiguration { Output = TextWriter.Null });
        Directory.Delete(folder, recursive: true);

        Assert.Equal(ExitCode.Success, exitCode);
        await WaitForTextsAsync("Von der Kommandozeile");
    }

    [Fact]
    public async Task WrongPassword_IsExplained() =>
        await AssertProblemAsync(_settings with { Password = "wrong" }, "Anmeldung");

    // In both cases, a stranger could pretend to be the broker.
    [Fact]
    public async Task CertificateThatCannotBeTrusted_IsExplained()
    {
        BrokerOptions encrypted = _fixture.Encrypt(_settings);

        await AssertProblemAsync(encrypted with { CaCertificateFile = "" }, "Zertifikat");
        await AssertProblemAsync(encrypted with { TlsServerName = "other.test" }, "Zertifikat");
    }

    private async Task AssertProblemAsync(BrokerOptions options, string expected)
    {
        using LiveOptions<BrokerOptions> live = LiveOptionsFactory.Create(options);
        _shown.Clear();
        _consumer = CreateConsumer(live);

        await _consumer.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => !_shown.IsEmpty, "the problem was reported");
        await StopConsumerAsync();
        _center.DismissAll();

        NotificationMessage warning = Assert.Single(_shown);
        Assert.Equal(NotificationSeverity.Warning, warning.Severity);
        Assert.Contains(expected, warning.DisplayText, StringComparison.Ordinal);
    }

    private RabbitMqConsumerService CreateConsumer(LiveOptions<BrokerOptions> options) => new(
        options,
        _connector,
        _center,
        new MemoryStore<BrokerDocument>(),
        _time,
        new ListLogger<RabbitMqConsumerService>());

    private async Task StartConsumerAsync(LiveOptions<BrokerOptions>? options = null)
    {
        _consumer = CreateConsumer(options ?? _options);
        await _consumer.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(IsConsumerConnected, "the consumer is connected");
    }

    private async Task StopConsumerAsync()
    {
        if (_consumer is null)
            return;

        await _consumer.StopAsync(CancellationToken.None);
        _consumer.Dispose();
        _consumer = null;
    }

    private async Task ConnectAsync()
    {
        await DisconnectAsync();

        ConnectionFactory factory = new()
        {
            HostName = _settings.HostName,
            Port = _settings.Port,
            UserName = _settings.UserName,
            Password = _settings.Password,
            AutomaticRecoveryEnabled = false,
        };
        _connection = await factory.CreateConnectionAsync();
        _channel = await _connection.CreateChannelAsync();
    }

    private async Task DisconnectAsync()
    {
        if (_channel is not null)
            await _channel.DisposeAsync();
        if (_connection is not null)
            await _connection.DisposeAsync();
    }

    private bool IsConsumerConnected()
    {
        // Asking for a missing queue closes the channel, so this uses a new one every time.
        return Task.Run(async () =>
        {
            await using IChannel channel = await _connection!.CreateChannelAsync();
            try
            {
                return await channel.ConsumerCountAsync(_settings.QueueName) == 1;
            }
            catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
            {
                return false;
            }
        }).GetAwaiter().GetResult();
    }

    private async Task PublishTextsAsync(params string[] texts)
    {
        foreach (string text in texts)
        {
            // The first try can fail when the connection was just closed by the broker.
            NotificationMessage message = new() { Text = text };
            Assert.True(await _publisher.PublishAsync(message) || await _publisher.PublishAsync(message));
        }
    }

    private async Task WaitForTextsAsync(params string[] expected)
    {
        await Wait.UntilAsync(() => _shown.Count >= expected.Length, $"{expected.Length} message(s) were shown");
        Assert.Equal(expected, _shown.Select(message => message.DisplayText));
    }
}
