namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// Creates notifications of the app itself. The source is a fixed name, so rules for a sender
/// still apply after the language has changed. The title is what the user reads.
/// </summary>
public static class AppMessages
{
    /// <summary>The sender of general messages of the app.</summary>
    public const string AppSource = "DeskDuck";

    /// <summary>Creates a general message of the app.</summary>
    /// <param name="text">The text.</param>
    /// <param name="severity">The importance.</param>
    public static NotificationMessage Create(
        string text,
        NotificationSeverity severity = NotificationSeverity.Info) =>
        Create(AppSource, AppSource, text, severity);

    /// <summary>Creates a message of one part of the app.</summary>
    /// <param name="source">The fixed name of the sender.</param>
    /// <param name="title">The title in the current language.</param>
    /// <param name="text">The text.</param>
    /// <param name="severity">The importance.</param>
    public static NotificationMessage Create(
        string source,
        string title,
        string text,
        NotificationSeverity severity) => new()
        {
            Source = source,
            Title = title,
            Text = text,
            Severity = severity,
        };
}
