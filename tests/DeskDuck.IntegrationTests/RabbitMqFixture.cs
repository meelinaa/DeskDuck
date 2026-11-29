using DeskDuck.Infrastructure.Messaging;
using Testcontainers.RabbitMq;

namespace DeskDuck.IntegrationTests;

/// <summary>
/// Starts one RabbitMQ container for all tests. Each test uses its own queue.
/// </summary>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    /// <summary>
    /// When this environment variable is "true", a missing Docker fails the tests instead of
    /// skipping them. CI sets it, so the tests can never be left out unnoticed.
    /// </summary>
    public const string RequireDockerVariable = "DESKDUCK_REQUIRE_DOCKER";

    private const string Image = "rabbitmq:3.13-alpine";
    private const string UserName = "test-user";
    private const string Password = "test-password";

    private RabbitMqContainer? _container;
    private Exception? _startError;

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new RabbitMqBuilder(Image)
                .WithUsername(UserName)
                .WithPassword(Password)
                .Build();
            await _container.StartAsync();
        }
        catch (Exception ex) when (!IsDockerRequired())
        {
            _startError = ex;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }

    /// <summary>
    /// Returns the connection settings with a new queue name, or skips the test without Docker.
    /// The port is random, so this also proves that a custom port works everywhere.
    /// </summary>
    internal RabbitMqOptions CreateOptions()
    {
        if (_startError is not null)
            Assert.Skip($"RabbitMQ container not available: {_startError.Message}");

        return new RabbitMqOptions
        {
            HostName = _container!.Hostname,
            Port = _container.GetMappedPublicPort(5672),
            UserName = UserName,
            Password = Password,
            QueueName = $"test-{Guid.NewGuid():N}",
        };
    }

    private static bool IsDockerRequired() => string.Equals(
        Environment.GetEnvironmentVariable(RequireDockerVariable), "true", StringComparison.OrdinalIgnoreCase);
}
