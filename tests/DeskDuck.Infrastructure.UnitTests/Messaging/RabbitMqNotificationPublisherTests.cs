using System.Collections.Concurrent;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Infrastructure.Messaging;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using RabbitMQ.Client;

namespace DeskDuck.Infrastructure.UnitTests.Messaging;

public sealed class RabbitMqNotificationPublisherTests : IAsyncDisposable
{
    private static readonly NotificationMessage Message = new() { Source = "Test", Text = "Hallo" };

    private readonly FakeTimeProvider _time = new();
    private readonly ListLogger<RabbitMqNotificationPublisher> _logger = new();
    private readonly TestOptionsMonitor<BrokerOptions> _monitor =
        new(new BrokerOptions { Password = "password", QueueName = "queue" });

    private readonly Mock<IRabbitMqConnector> _connector = new();
    private readonly ConcurrentQueue<Mock<IConnection>> _connections = new();
    private readonly ConcurrentQueue<BasicProperties> _published = new();
    private readonly LiveOptions<BrokerOptions> _options;
    private readonly RabbitMqNotificationPublisher _publisher;

    private bool _channelIsOpen = true;
    private Exception? _connectError;
    private Exception? _channelError;
    private Func<CancellationToken, Task> _onPublish = _ => Task.CompletedTask;

    public RabbitMqNotificationPublisherTests()
    {
        _connector
            .Setup(c => c.ConnectAsync(
                It.IsAny<BrokerOptions>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => _connectError is null
                ? Task.FromResult(CreateConnection())
                : Task.FromException<IConnection>(_connectError));

        _options = _monitor.ToLiveOptions();
        _publisher = new RabbitMqNotificationPublisher(_options, _connector.Object, _time, _logger);
    }

    public async ValueTask DisposeAsync()
    {
        await _publisher.DisposeAsync();
        _options.Dispose();
    }

    [Fact]
    public async Task Publish_SendsADurableMessageWithALimitedLifetime()
    {
        Assert.True(await _publisher.PublishAsync(Message));

        BasicProperties properties = Assert.Single(_published);
        Assert.True(properties.Persistent);
        Assert.Equal("application/json", properties.ContentType);
        Assert.Equal("600000", properties.Expiration);
    }

    // With this ID, the app recognizes a message that arrives twice.
    [Fact]
    public async Task EveryMessage_HasAnId()
    {
        await _publisher.PublishAsync(Message);
        await _publisher.PublishAsync(Message);
        await _publisher.PublishAsync(Message with { Id = "own" });

        string?[] ids = [.. _published.Select(properties => properties.MessageId)];
        Assert.Equal(3, ids.Distinct().Count());
        Assert.DoesNotContain(ids, string.IsNullOrWhiteSpace);
        Assert.Equal("own", ids[2]);
    }

    [Fact]
    public async Task Publish_ReusesTheConnection()
    {
        await _publisher.PublishAsync(Message);
        await _publisher.PublishAsync(Message);

        Assert.Single(_connections);
        Assert.Equal(2, _published.Count);
    }

    [Fact]
    public async Task Publish_WhenTheSettingsChanged_UsesANewConnection()
    {
        await _publisher.PublishAsync(Message);

        _monitor.Reload(_monitor.CurrentValue with { Port = 5673 });
        await _publisher.PublishAsync(Message);

        Assert.Equal(2, _connections.Count);
        _connections.First().Verify(c => c.DisposeAsync(), Times.Once);
        _connector.Verify(c => c.ConnectAsync(
            It.Is<BrokerOptions>(o => o.Port == 5673), It.IsAny<string>(), It.IsAny<CancellationToken>()));
    }

    // Previously old connections were closed but never released.
    [Fact]
    public async Task Publish_WhenTheChannelIsClosed_ReplacesTheConnection()
    {
        await _publisher.PublishAsync(Message);

        _channelIsOpen = false;
        Assert.True(await _publisher.PublishAsync(Message));

        Assert.Equal(2, _connections.Count);
        _connections.First().Verify(c => c.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task Publish_WhenTheBrokerIsUnavailable_ReturnsFalseAndLogsTheErrorOnce()
    {
        _connectError = new IOException("offline");

        Assert.False(await _publisher.PublishAsync(Message));
        Assert.False(await _publisher.PublishAsync(Message));
        Assert.Equal(1, _logger.Count(LogLevel.Error));

        _connectError = null;
        Assert.True(await _publisher.PublishAsync(Message));

        _channelIsOpen = false;
        _connectError = new IOException("offline again");
        Assert.False(await _publisher.PublishAsync(Message));
        Assert.Equal(2, _logger.Count(LogLevel.Error));
    }

    [Fact]
    public async Task Publish_WhenTheBrokerRefusesTheMessage_ConnectsAgainNextTime()
    {
        _onPublish = _ => throw new IOException("returned");
        Assert.False(await _publisher.PublishAsync(Message));

        _onPublish = _ => Task.CompletedTask;
        Assert.True(await _publisher.PublishAsync(Message));

        Assert.Equal(2, _connections.Count);
    }

    [Fact]
    public async Task Publish_WhenTheChannelCannotBeOpened_ReleasesTheConnection()
    {
        _channelError = new IOException("no channel");

        Assert.False(await _publisher.PublishAsync(Message));

        Assert.Single(_connections).Verify(c => c.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task Publish_WithoutConfirmation_EndsAfterTheTimeLimit()
    {
        TaskCompletionSource started = new();
        _onPublish = token =>
        {
            started.SetResult();
            return Task.Delay(Timeout.Infinite, token);
        };

        Task<bool> publishing = _publisher.PublishAsync(Message);
        await started.Task.WaitAsync(Wait.Timeout);
        _time.Advance(RabbitMqNotificationPublisher.PublishTimeout);

        Assert.False(await publishing.WaitAsync(Wait.Timeout));
    }

    [Fact]
    public async Task Publish_WhenCanceled_Throws()
    {
        using CancellationTokenSource cancellation = new();
        _onPublish = async token =>
        {
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _publisher.PublishAsync(Message, cancellation.Token));

        Assert.Equal(0, _logger.Count(LogLevel.Error));
    }

    // A channel must not be used by several callers at once. Previously only connecting was protected.
    [Fact]
    public async Task Publish_FromSeveralCallers_IsDoneOneAfterTheOther()
    {
        int active = 0;
        int mostActive = 0;
        _onPublish = async token =>
        {
            mostActive = Math.Max(mostActive, Interlocked.Increment(ref active));
            await Task.Delay(2, token);
            Interlocked.Decrement(ref active);
        };

        bool[] results = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(_ => Task.Run(() => _publisher.PublishAsync(Message))));

        Assert.All(results, Assert.True);
        Assert.Equal(1, mostActive);
        Assert.Single(_connections);
    }

    [Fact]
    public async Task Dispose_ClosesTheConnection()
    {
        await _publisher.PublishAsync(Message);

        await _publisher.DisposeAsync();

        Assert.Single(_connections).Verify(c => c.DisposeAsync(), Times.Once);
    }

    private IConnection CreateConnection()
    {
        // Every new connection works again.
        _channelIsOpen = true;

        Mock<IChannel> channel = new();
        channel.SetupGet(c => c.IsOpen).Returns(() => _channelIsOpen);
        channel
            .Setup(c => c.BasicPublishAsync(
                "",
                "queue",
                true,
                It.IsAny<BasicProperties>(),
                It.IsAny<ReadOnlyMemory<byte>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (string _, string _, bool _, BasicProperties properties,
                ReadOnlyMemory<byte> _, CancellationToken token) =>
            {
                await _onPublish(token);
                _published.Enqueue(properties);
            });

        Mock<IConnection> connection = new();
        connection.SetupGet(c => c.IsOpen).Returns(true);
        connection
            .Setup(c => c.CreateChannelAsync(
                It.Is<CreateChannelOptions>(o =>
                    o.PublisherConfirmationsEnabled && o.PublisherConfirmationTrackingEnabled),
                It.IsAny<CancellationToken>()))
            .Returns(() => _channelError is null
                ? Task.FromResult(channel.Object)
                : Task.FromException<IChannel>(_channelError));

        _connections.Enqueue(connection);
        return connection.Object;
    }
}
