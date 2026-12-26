using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>Converts notifications to and from the JSON used in the queue.</summary>
internal static class NotificationSerializer
{
    /// <summary>The content type of the messages.</summary>
    public const string ContentType = "application/json";

    /// <summary>Converts a notification to UTF-8 JSON.</summary>
    /// <param name="message">The notification.</param>
    public static byte[] Serialize(NotificationMessage message) =>
        JsonSerializer.SerializeToUtf8Bytes(message, NotificationJsonContext.Default.NotificationMessage);

    /// <summary>Reads a notification that can be shown.</summary>
    /// <param name="body">The message body.</param>
    /// <param name="message">The notification.</param>
    /// <returns><c>false</c> when the body is not valid JSON or contains nothing to show.</returns>
    public static bool TryDeserialize(
        ReadOnlySpan<byte> body,
        [NotNullWhen(true)] out NotificationMessage? message)
    {
        try
        {
            message = JsonSerializer.Deserialize(body, NotificationJsonContext.Default.NotificationMessage);
        }
        catch (JsonException)
        {
            message = null;
        }

        if (message is { HasContent: true })
            return true;

        message = null;
        return false;
    }
}
