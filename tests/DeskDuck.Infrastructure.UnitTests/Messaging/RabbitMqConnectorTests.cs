using DeskDuck.Infrastructure.Messaging;
using RabbitMQ.Client;

namespace DeskDuck.Infrastructure.UnitTests.Messaging;

public sealed class RabbitMqConnectorTests
{
    private static readonly RabbitMqOptions Options = new()
    {
        HostName = "broker.local",
        Port = 5673,
        UserName = "user",
        Password = "secret",
    };

    // Previously the consumer ignored the port: messages went to one broker and were expected from another.
    [Fact]
    public void CreateFactory_UsesAllConnectionSettings()
    {
        ConnectionFactory factory = RabbitMqConnector.CreateFactory(Options, "client");

        Assert.Equal("broker.local", factory.HostName);
        Assert.Equal(5673, factory.Port);
        Assert.Equal("user", factory.UserName);
        Assert.Equal("secret", factory.Password);
        Assert.Equal("client", factory.ClientProvidedName);
    }

    [Fact]
    public void CreateFactory_TurnsOffTheBuiltInRecovery()
    {
        ConnectionFactory factory = RabbitMqConnector.CreateFactory(Options, "client");

        Assert.False(factory.AutomaticRecoveryEnabled);
        Assert.False(factory.TopologyRecoveryEnabled);
    }

    [Fact]
    public void Options_AsText_DoNotContainThePassword() =>
        Assert.DoesNotContain("secret", Options.ToString(), StringComparison.Ordinal);
}
