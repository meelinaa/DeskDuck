using RabbitMQ.Client;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>Defines the notification queue in one place.</summary>
internal static class NotificationQueue
{
    /// <summary>Creates the queue if it does not exist yet.</summary>
    /// <remarks>
    /// Keep these arguments stable. RabbitMQ refuses to declare an existing queue with different
    /// ones. A dead-letter exchange can be added with a broker policy instead.
    /// </remarks>
    /// <param name="channel">The channel to use.</param>
    /// <param name="queueName">The name of the queue.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public static Task DeclareAsync(IChannel channel, string queueName, CancellationToken cancellationToken) =>
        channel.QueueDeclareAsync(
            queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);
}
