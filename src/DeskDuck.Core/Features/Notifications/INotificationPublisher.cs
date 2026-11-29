namespace DeskDuck.Core.Features.Notifications;

/// <summary>Publishes notifications to the message broker.</summary>
public interface INotificationPublisher
{
    /// <summary>
    /// Publishes a notification. Broker problems are logged and reported through the result,
    /// so an outage cannot crash the caller.
    /// </summary>
    /// <param name="message">The notification to publish.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns><c>true</c> when the broker confirmed the message; otherwise <c>false</c>.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    Task<bool> PublishAsync(NotificationMessage message, CancellationToken cancellationToken = default);
}
