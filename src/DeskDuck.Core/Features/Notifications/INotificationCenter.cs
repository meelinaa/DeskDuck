namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// The single place every notification goes through, no matter who sent it. Notifications are
/// shown one after the other. All members are thread-safe.
/// </summary>
public interface INotificationCenter
{
    /// <summary>
    /// Raised when <see cref="Snapshot"/> has changed, possibly on a background thread.
    /// </summary>
    event Action? Changed;

    /// <summary>Gets what is visible and how much is waiting.</summary>
    NotificationSnapshot Snapshot { get; }

    /// <summary>Shows a notification of the app itself as soon as it is its turn.</summary>
    /// <param name="message">The notification.</param>
    /// <param name="isImportant">
    /// Whether it comes first and is shown even if its sender is muted or "do not disturb" is on.
    /// </param>
    void Post(NotificationMessage message, bool isImportant = false);

    /// <summary>Shows a notification and waits until it is done.</summary>
    /// <param name="message">The notification.</param>
    /// <param name="cancellationToken">
    /// Removes the notification if it is still waiting. If it is already visible, the wait ends
    /// normally, because it has been seen.
    /// </param>
    /// <returns>What happened to the notification.</returns>
    /// <exception cref="OperationCanceledException">It was canceled before it became visible.</exception>
    Task<NotificationResult> ShowAsync(NotificationMessage message, CancellationToken cancellationToken);

    /// <summary>Writes a notification to the history without showing it.</summary>
    /// <param name="message">The notification.</param>
    void Skip(NotificationMessage message);

    /// <summary>Closes the visible notification. The next one follows at once.</summary>
    void Dismiss();

    /// <summary>Closes the visible notification and all waiting ones. They stay in the history.</summary>
    void DismissAll();
}

/// <summary>The state of the notification center at one point in time.</summary>
/// <param name="Current">The visible notification, or <c>null</c>.</param>
/// <param name="WaitingCount">How many notifications are waiting in the app.</param>
public readonly record struct NotificationSnapshot(NotificationMessage? Current, int WaitingCount);

/// <summary>What happened to a notification.</summary>
public enum NotificationResult
{
    /// <summary>It was visible until its time was over, or it was closed.</summary>
    Shown,

    /// <summary>It was only written to the history because of a rule or "do not disturb".</summary>
    Hidden,

    /// <summary>The user closed all notifications at once.</summary>
    AllDismissed,
}
