using System.Security.Cryptography;
using DeskDuck.Core.Features.Notifications;
using RabbitMQ.Client.Events;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>
/// Recognizes messages that arrive twice. RabbitMQ delivers a message again when the connection
/// breaks before it was acknowledged. A sender can also repeat a message with the same ID.
/// </summary>
internal sealed class RecentMessages
{
    /// <summary>How many messages are remembered.</summary>
    internal const int Capacity = 200;

    private readonly Lock _lock = new();
    private readonly HashSet<string> _keys = [with(StringComparer.Ordinal)];
    private readonly Queue<string> _order = new();

    /// <summary>Checks whether a message was already shown.</summary>
    /// <param name="delivery">The message as it was delivered.</param>
    /// <param name="message">The content of the message.</param>
    public bool Contains(BasicDeliverEventArgs delivery, NotificationMessage message)
    {
        lock (_lock)
        {
            // Without an ID, the same content can be a new message. Only if RabbitMQ says that it
            // delivers the message again, it is the same one.
            return (GetId(delivery, message) is { } key && _keys.Contains(key))
                || (delivery.Redelivered && _keys.Contains(GetContentKey(delivery)));
        }
    }

    /// <summary>Remembers that a message was shown.</summary>
    /// <param name="delivery">The message as it was delivered.</param>
    /// <param name="message">The content of the message.</param>
    public void Add(BasicDeliverEventArgs delivery, NotificationMessage message)
    {
        lock (_lock)
        {
            Add(GetContentKey(delivery));
            if (GetId(delivery, message) is { } key)
                Add(key);
        }
    }

    private static string? GetId(BasicDeliverEventArgs delivery, NotificationMessage message)
    {
        string? id = string.IsNullOrWhiteSpace(message.Id) ? delivery.BasicProperties.MessageId : message.Id;

        // Two senders can use the same simple ID, for example "1".
        return string.IsNullOrWhiteSpace(id) ? null : $"id:{message.Source?.Trim()}/{id.Trim()}";
    }

    private static string GetContentKey(BasicDeliverEventArgs delivery) =>
        Convert.ToHexString(SHA256.HashData(delivery.Body.Span));

    private void Add(string key)
    {
        if (!_keys.Add(key))
            return;

        _order.Enqueue(key);
        if (_order.Count > Capacity)
            _keys.Remove(_order.Dequeue());
    }
}
