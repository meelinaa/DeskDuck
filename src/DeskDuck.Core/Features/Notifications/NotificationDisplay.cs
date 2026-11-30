namespace DeskDuck.Core.Features.Notifications;

/// <summary>Display rules shared by the overlay and the message consumer.</summary>
public static class NotificationDisplay
{
    /// <summary>
    /// How long a notification stays visible unless the user closes it. The consumer waits just as
    /// long before it acknowledges a message, so the next one cannot replace it early.
    /// </summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(30);
}
