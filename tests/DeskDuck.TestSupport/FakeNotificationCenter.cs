using System.Collections.Concurrent;
using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.TestSupport;

/// <summary>A notification center that only records what it gets.</summary>
public sealed class FakeNotificationCenter : INotificationCenter
{
    private readonly ConcurrentQueue<(NotificationMessage Message, bool IsImportant)> _posted = new();

    public event Action? Changed;

    public NotificationSnapshot Snapshot { get; private set; }

    /// <summary>Gets the messages in the order in which they were posted.</summary>
    public IReadOnlyList<NotificationMessage> Posted => [.. _posted.Select(item => item.Message)];

    public IReadOnlyList<NotificationMessage> Important =>
        [.. _posted.Where(item => item.IsImportant).Select(item => item.Message)];

    /// <summary>Gets the texts of the posted messages.</summary>
    public IReadOnlyList<string> Texts => [.. Posted.Select(message => message.DisplayText)];

    public int DismissCount { get; private set; }

    public int DismissAllCount { get; private set; }

    /// <summary>Called for each posted message, for example to check what else happened at that moment.</summary>
    public Action<NotificationMessage>? OnPost { get; set; }

    public void Post(NotificationMessage message, bool isImportant = false)
    {
        _posted.Enqueue((message, isImportant));
        OnPost?.Invoke(message);
    }

    public Task<NotificationResult> ShowAsync(NotificationMessage message, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Use a mock to control when a message was seen.");

    public void Skip(NotificationMessage message) =>
        throw new NotSupportedException("Use a mock to check skipped messages.");

    public void Dismiss() => DismissCount++;

    public void DismissAll() => DismissAllCount++;

    /// <summary>Reports a new state.</summary>
    public void Show(NotificationMessage? message, int waitingCount = 0)
    {
        Snapshot = new NotificationSnapshot(message, waitingCount);
        Changed?.Invoke();
    }
}
