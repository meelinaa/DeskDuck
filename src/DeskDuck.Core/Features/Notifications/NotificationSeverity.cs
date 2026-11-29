using System.Text.Json.Serialization;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>The importance of a notification. It decides the color of the title.</summary>
[JsonConverter(typeof(NotificationSeverityJsonConverter))]
public enum NotificationSeverity
{
    /// <summary>No severity, or one this version does not know.</summary>
    None = 0,

    /// <summary>General information.</summary>
    Info,

    /// <summary>Something recovered or finished successfully.</summary>
    Success,

    /// <summary>Something needs attention.</summary>
    Warning,

    /// <summary>Something failed.</summary>
    Error,
}
