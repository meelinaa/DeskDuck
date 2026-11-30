using DeskDuck.Core.Features.Notifications;
using RabbitMQ.Client;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>
/// Opens broker connections. Publisher and consumer share it, so both always use the same settings.
/// </summary>
internal interface IRabbitMqConnector
{
    /// <summary>Opens a new connection.</summary>
    /// <param name="options">The connection settings.</param>
    /// <param name="clientName">The name shown in the RabbitMQ management interface.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    Task<IConnection> ConnectAsync(
        BrokerOptions options,
        string clientName,
        CancellationToken cancellationToken);
}
