using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// Reads severities as case-insensitive text and tolerates unknown values. Any program can publish
/// notifications, and an unusual severity is no reason to drop the whole message.
/// </summary>
public sealed class NotificationSeverityJsonConverter : JsonConverter<NotificationSeverity>
{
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

        string? text = reader.GetString()?.Trim();

        // Enum.TryParse also accepts numbers such as "42", so only defined names count.
        return Enum.TryParse(text, ignoreCase: true, out NotificationSeverity severity)
            && Enum.IsDefined(severity)
            && !char.IsAsciiDigit(text![0])
                ? severity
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
