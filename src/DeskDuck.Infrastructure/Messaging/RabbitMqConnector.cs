using RabbitMQ.Client;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>Opens connections with the RabbitMQ client library.</summary>
internal sealed class RabbitMqConnector : IRabbitMqConnector
{
    /// <inheritdoc/>
    public Task<IConnection> ConnectAsync(
        RabbitMqOptions options,
        string clientName,
        CancellationToken cancellationToken) =>
        CreateFactory(options, clientName).CreateConnectionAsync(cancellationToken);

    /// <summary>Translates the options into a connection factory.</summary>
    /// <param name="options">The connection settings.</param>
    /// <param name="clientName">The client name.</param>
    internal static ConnectionFactory CreateFactory(RabbitMqOptions options, string clientName) => new()
    {
        HostName = options.HostName,
        Port = options.Port,
        UserName = options.UserName,
        Password = options.Password,
        ClientProvidedName = clientName,
        RequestedConnectionTimeout = TimeSpan.FromSeconds(10),

        // Publisher and consumer reconnect on their own. The recovery built into the library would
        // compete with that and keep connections alive that have already been replaced.
        AutomaticRecoveryEnabled = false,
        TopologyRecoveryEnabled = false,
    };
}
