using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// Reads severities as case-insensitive text and tolerates unknown values. Any program can publish
/// notifications, and an unusual severity is no reason to drop the whole message.
/// </summary>
public sealed class NotificationSeverityJsonConverter : JsonConverter<NotificationSeverity>
{
    // Enum.TryParse alone is not enough: it also accepts numbers such as "+1" and lists such as
    // "Info, Success", which it would turn into Warning (1 | 2 = 3).
    private static readonly HashSet<string> Names =
        [with(StringComparer.OrdinalIgnoreCase), .. Enum.GetNames<NotificationSeverity>()];

    /// <inheritdoc/>
    public override NotificationSeverity Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return NotificationSeverity.None;
        }

        string text = reader.GetString()!.Trim();
        return Names.Contains(text)
            ? Enum.Parse<NotificationSeverity>(text, ignoreCase: true)
            : NotificationSeverity.None;
    }

    /// <inheritdoc/>
    public override void Write(
        Utf8JsonWriter writer,
        NotificationSeverity value,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
