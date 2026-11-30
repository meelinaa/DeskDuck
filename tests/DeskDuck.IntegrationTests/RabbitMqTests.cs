using System.Collections.Concurrent;
using System.Text;
using CommunityToolkit.Mvvm.Messaging;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Infrastructure.Messaging;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;
using RabbitMQ.Client;

namespace DeskDuck.IntegrationTests;

public sealed class RabbitMqTests : IClassFixture<RabbitMqFixture>, IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new();
    private readonly StrongReferenceMessenger _messenger = new();
    private readonly ConcurrentQueue<ShowNotificationMessage> _shown = new();
    private readonly RabbitMqConnector _connector = new();
    private readonly RabbitMqOptions _settings;
    private readonly LiveOptions<RabbitMqOptions> _options;
    private readonly RabbitMqNotificationPublisher _publisher;
    private RabbitMqConsumerService? _consumer;

    // A separate connection, so the tests do not check the code with itself.
    private IConnection? _connection;
    private IChannel? _channel;

    public RabbitMqTests(RabbitMqFixture fixture)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        _settings = fixture.CreateOptions();
        _options = LiveOptionsFactory.Create(_settings);
        _publisher = new RabbitMqNotificationPublisher(
            _options, _connector, TimeProvider.System, new ListLogger<RabbitMqNotificationPublisher>());
        _messenger.Register<ShowNotificationMessage>(this, (_, message) => _shown.Enqueue(message));
    }

    private IChannel Channel => _channel!;

    public async ValueTask InitializeAsync()
    {
        ConnectionFactory factory = new()
        {
            HostName = _settings.HostName,
            Port = _settings.Port,
            UserName = _settings.UserName,
            Password = _settings.Password,
        };
        _connection = await factory.CreateConnectionAsync();
        _channel = await _connection.CreateChannelAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await StopConsumerAsync();
        await _publisher.DisposeAsync();
        _options.Dispose();

        if (_channel is not null)
            await _channel.DisposeAsync();
        if (_connection is not null)
            await _connection.DisposeAsync();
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

        _time.Advance(NotificationDisplay.Duration);
        await WaitForTextsAsync("Erste", "Zweite");
    }

    // The clock stands still here, so only closing the first message can bring up the second one.
    [Fact]
    public async Task ClosedMessage_MakesRoomForTheNextOne()
    {
        await StartConsumerAsync();
        await PublishTextsAsync("Erste", "Zweite");
        await WaitForTextsAsync("Erste");

        _shown.First().Dismiss();

        await WaitForTextsAsync("Erste", "Zweite");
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
    public async Task WrongPassword_IsExplained()
    {
        using LiveOptions<RabbitMqOptions> wrong =
            LiveOptionsFactory.Create(_settings with { Password = "wrong" });
        _consumer = CreateConsumer(wrong);

        await _consumer.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => !_shown.IsEmpty, "the problem was reported");
        await StopConsumerAsync();

        ShowNotificationMessage warning = Assert.Single(_shown);
        Assert.True(warning.IsPersistent);
        Assert.Contains("Anmeldung", warning.Notification.DisplayText, StringComparison.Ordinal);
    }

    private RabbitMqConsumerService CreateConsumer(LiveOptions<RabbitMqOptions> options) =>
        new(options, _connector, _messenger, _time, new ListLogger<RabbitMqConsumerService>());

    private async Task StartConsumerAsync()
    {
        _consumer = CreateConsumer(_options);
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
            Assert.True(await _publisher.PublishAsync(new NotificationMessage { Text = text }));
    }

    private async Task WaitForTextsAsync(params string[] expected)
    {
        await Wait.UntilAsync(() => _shown.Count >= expected.Length, $"{expected.Length} message(s) were shown");
        Assert.Equal(expected, _shown.Select(message => message.Notification.DisplayText));
    }
}
