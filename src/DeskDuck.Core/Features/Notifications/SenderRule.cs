using System.Text.Json.Serialization;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>How the notifications of one sender are treated.</summary>
public sealed record SenderRule
{
    /// <summary>The sender. Upper and lower case do not matter.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>How important the sender is.</summary>
    public SenderMode Mode { get; set; }

    /// <summary>The display time in seconds, or <c>null</c> for the general one.</summary>
    public int? DisplaySeconds { get; set; }
}

/// <summary>How important a sender is.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SenderMode>))]
public enum SenderMode
{
    /// <summary>Its notifications are shown in the usual order.</summary>
    Normal,

    /// <summary>Its notifications come first and are also shown while "do not disturb" is on.</summary>
    Important,

    /// <summary>Its notifications are only written to the history.</summary>
    Muted,
}
