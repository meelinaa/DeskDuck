namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// In-process message asking the overlay to show a notification. It also tells the sender when
/// the user closes it.
/// </summary>
/// <param name="notification">The notification to show.</param>
/// <param name="isPersistent">Whether it stays visible until it is replaced or closed.</param>
public sealed class ShowNotificationMessage(NotificationMessage notification, bool isPersistent = false)
{
    private readonly TaskCompletionSource _dismissed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets the notification to show.</summary>
    public NotificationMessage Notification { get; } = notification;

    /// <summary>
    /// Gets a value indicating whether the notification stays visible until it is replaced or
    /// closed. Otherwise it disappears after <see cref="NotificationDisplay.Duration"/>.
    /// </summary>
    public bool IsPersistent { get; } = isPersistent;

    /// <summary>Gets a task that completes when the user closes the notification.</summary>
    public Task Dismissed => _dismissed.Task;

    /// <summary>Records that the user closed the notification.</summary>
    public void Dismiss() => _dismissed.TrySetResult();
}
