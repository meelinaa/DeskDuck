using System.Text.Json.Serialization;
using DeskDuck.Core.Common;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// A notification as it travels through the message broker.
/// Every property is optional, because any program can publish messages. The
/// <c>Display…</c> properties turn this raw input into what the speech bubble shows.
/// </summary>
public sealed record NotificationMessage
{
    /// <summary>
    /// An ID chosen by the sender. If a message with the same ID arrives again, it is not shown twice.
    /// </summary>
    public string? Id { get; init; }

    /// <summary>The program or feature that sent the message, for example "SystemMonitor".</summary>
    public string? Source { get; init; }

    /// <summary>How important the message is.</summary>
    public NotificationSeverity Severity { get; init; }

    /// <summary>The title. <see cref="Source"/> is used when it is missing.</summary>
    public string? Title { get; init; }

    /// <summary>The message text.</summary>
    public string? Text { get; init; }

    /// <summary>An alternative to <see cref="Text"/>, which it overrides when both are set.</summary>
    public string? Message { get; init; }

    /// <summary>A web address that belongs to the message.</summary>
    public string? Link { get; init; }

    /// <summary>Gets the title to show.</summary>
    [JsonIgnore]
    public string DisplayTitle => FirstWithText(Title, Source) ?? Strings.Notification;

    /// <summary>Gets the text to show, or an empty string.</summary>
    [JsonIgnore]
    public string DisplayText => FirstWithText(Message, Text) ?? string.Empty;

    /// <summary>
    /// Gets the link to offer, or <c>null</c>. Only web addresses are allowed: messages come from
    /// other programs, and a click must never start a file or another application.
    /// </summary>
    [JsonIgnore]
    public Uri? DisplayLink => WebAddress.TryParse(Link, out Uri? address) ? address : null;

    /// <summary>Gets a value indicating whether there is anything worth showing.</summary>
    [JsonIgnore]
    public bool HasContent => DisplayText.Length > 0 || !string.IsNullOrWhiteSpace(Title);

    private static string? FirstWithText(string? first, string? second)
    {
        if (!string.IsNullOrWhiteSpace(first))
            return first;

        return string.IsNullOrWhiteSpace(second) ? null : second;
    }
}
