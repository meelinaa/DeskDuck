using DeskDuck.Core.Common;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// Creates notifications of the app itself. The source is a fixed name, so rules for a sender
/// still apply after the language has changed. The title is what the user reads.
/// </summary>
public static class AppMessages
{
    /// <summary>The sender of general messages of the app.</summary>
    public const string AppSource = "DeskDuck";

    /// <summary>The longest title, sender or ID of a message from another program.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The longest text of a message from another program.</summary>
    public const int MaxTextLength = 4000;

    /// <summary>The longest link of a message from another program. Longer links are dropped.</summary>
    public const int MaxLinkLength = 2000;

    private const string OtherProgramMark = " (external)";

    // The app's own senders. Their messages never come from other programs.
    private static readonly string[] OwnSources =
    [
        AppSource,
        Focus.FocusTimer.Source,
        Reminders.ReminderService.Source,
        SystemMonitor.SystemMonitorService.Source,
        Weather.WeatherService.Source,
    ];

    /// <summary>
    /// Prepares a message from another program, through RabbitMQ or the command line.
    /// <list type="bullet">
    ///   <item>Its parts are limited in length. Previously any program could send megabytes, and the
    ///   history kept 200 of them and wrote them to disk after every notification.</item>
    ///   <item>It cannot use the name of one of the app's own senders. Otherwise it could look
    ///   like a warning of the app, and the rules for that sender would apply to it.</item>
    /// </list>
    /// </summary>
    /// <param name="message">The message as it was received.</param>
    public static NotificationMessage FromOtherProgram(NotificationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        string? source = TextLength.Limit(message.Source?.Trim(), MaxNameLength);
        if (source is not null && OwnSources.Contains(source, StringComparer.OrdinalIgnoreCase))
            source += OtherProgramMark;

        return message with
        {
            Id = TextLength.Limit(message.Id, MaxNameLength),
            Source = source,
            Title = TextLength.Limit(message.Title, MaxNameLength),
            Text = TextLength.Limit(message.Text, MaxTextLength),
            Message = TextLength.Limit(message.Message, MaxTextLength),
            Link = message.Link?.Length > MaxLinkLength ? null : message.Link,
        };
    }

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
