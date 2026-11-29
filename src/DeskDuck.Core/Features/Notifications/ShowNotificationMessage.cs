namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// In-process message asking the overlay to show a notification.
/// </summary>
/// <param name="Notification">The notification to show.</param>
/// <param name="IsPersistent">
/// <c>true</c> keeps it visible until it is replaced or dismissed; otherwise it disappears after
/// <see cref="NotificationDisplay.Duration"/>.
/// </param>
public sealed record ShowNotificationMessage(NotificationMessage Notification, bool IsPersistent = false);
