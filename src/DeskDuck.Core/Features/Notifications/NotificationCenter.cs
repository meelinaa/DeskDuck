using DeskDuck.Core.Common;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// Shows notifications one after the other and applies the sender rules and "do not disturb".
/// </summary>
/// <remarks>
/// One lock protects the state. Events and the history are only used after the lock is released,
/// so subscribers can safely call back. "Do not disturb" is only asked for its state under a lock;
/// it never calls back while it holds its own.
/// </remarks>
public sealed class NotificationCenter : INotificationCenter, IDisposable
{
    private readonly Lock _lock = new();

    // Protects the decision that a notification is missed together with the count of missed ones.
    // Previously "do not disturb" could end in between, and the notification was neither shown nor
    // part of the summary that followed.
    private readonly Lock _missedLock = new();
    private readonly PriorityQueue<Entry, (int Priority, long Number)> _waiting = new();
    private readonly LiveOptions<NotificationOptions> _options;
    private readonly IDoNotDisturb _doNotDisturb;
    private readonly NotificationHistory _history;
    private readonly TimeProvider _timeProvider;

    private Entry? _current;
    private long _lastNumber;
    private int _missedCount;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="NotificationCenter"/> class.</summary>
    /// <param name="options">The display time and the sender rules.</param>
    /// <param name="doNotDisturb">Decides whether notifications are held back.</param>
    /// <param name="history">Keeps all notifications.</param>
    /// <param name="timeProvider">The clock used for the display time.</param>
    public NotificationCenter(
        LiveOptions<NotificationOptions> options,
        IDoNotDisturb doNotDisturb,
        NotificationHistory history,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(doNotDisturb);

        _options = options;
        _doNotDisturb = doNotDisturb;
        _history = history;
        _timeProvider = timeProvider;
        _doNotDisturb.Changed += ReportMissed;
    }

    /// <inheritdoc/>
    public event Action? Changed;

    /// <inheritdoc/>
    public NotificationSnapshot Snapshot
    {
        get
        {
            lock (_lock)
            {
                return new NotificationSnapshot(_current?.Message, _waiting.Count);
            }
        }
    }

    /// <inheritdoc/>
    public void Post(NotificationMessage message, bool isImportant = false) =>
        _ = ShowAsync(message, isImportant, CancellationToken.None);

    /// <inheritdoc/>
    public Task<NotificationResult> ShowAsync(NotificationMessage message, CancellationToken cancellationToken) =>
        ShowAsync(message, isImportant: false, cancellationToken);

    /// <inheritdoc/>
    public void Skip(NotificationMessage message) => _history.Add(message, NotificationOutcome.Missed);

    /// <inheritdoc/>
    public void Dismiss()
    {
        Entry? current;
        lock (_lock)
        {
            current = _current;
        }

        if (current is not null)
            Finish(current);
    }

    /// <inheritdoc/>
    public void DismissAll()
    {
        List<Entry> waiting = [];
        lock (_lock)
        {
            while (_waiting.TryDequeue(out Entry? entry, out _))
                waiting.Add(entry);

            _current?.Complete(NotificationResult.AllDismissed);
            _current = null;
        }

        foreach (Entry entry in waiting)
        {
            _history.Add(entry.Message, NotificationOutcome.Missed);
            entry.Complete(NotificationResult.AllDismissed);
        }

        Changed?.Invoke();
    }

    /// <summary>Stops all timers. Notifications that are still waiting are canceled.</summary>
    public void Dispose()
    {
        _doNotDisturb.Changed -= ReportMissed;

        lock (_lock)
        {
            _disposed = true;
            _current?.Complete(NotificationResult.Shown);
            _current = null;

            while (_waiting.TryDequeue(out Entry? entry, out _))
                entry.Cancel();
        }
    }

    private Task<NotificationResult> ShowAsync(
        NotificationMessage message,
        bool isImportant,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<NotificationResult>(cancellationToken);

        NotificationOptions options = _options.Value;
        SenderRule? rule = options.FindRule(message.Source);

        // The user's choice also applies to the important messages of the app. Previously muting
        // the focus timer or the reminders in the history had no effect.
        if (rule?.Mode == SenderMode.Muted)
        {
            _history.Add(message, NotificationOutcome.Muted);
            return Task.FromResult(NotificationResult.Hidden);
        }

        bool comesFirst = isImportant || rule?.Mode == SenderMode.Important;
        if (!comesFirst && IsMissed(refresh: true))
        {
            _history.Add(message, NotificationOutcome.Missed);
            return Task.FromResult(NotificationResult.Hidden);
        }

        Entry entry = new(message, TimeSpan.FromSeconds(rule?.DisplaySeconds ?? options.DisplaySeconds), comesFirst);

        // Registered before the notification can be shown and finished. Previously finishing it
        // first left the registration on the token.
        entry.StopOn(() => Cancel(entry), cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            entry.Cancel();
            return Task.FromCanceled<NotificationResult>(cancellationToken);
        }

        Entry? shown;
        List<Entry> missed = [];
        lock (_lock)
        {
            // The app is closing, so nobody would see it anymore.
            if (_disposed)
            {
                entry.Cancel();
                return Task.FromCanceled<NotificationResult>(new CancellationToken(canceled: true));
            }

            _waiting.Enqueue(entry, (comesFirst ? 0 : 1, ++_lastNumber));
            shown = ShowNext(missed);
        }

        Report(shown, missed);
        return entry.Result;
    }

    /// <summary>Decides whether "do not disturb" holds a notification back, and counts it.</summary>
    /// <param name="refresh">
    /// Whether "do not disturb" checks the time and the screen first. Not under the lock: it can
    /// then report a change, and the summary of missed notifications would come back here.
    /// </param>
    private bool IsMissed(bool refresh)
    {
        if (refresh)
            _doNotDisturb.Refresh();

        lock (_missedLock)
        {
            if (!_doNotDisturb.IsActive)
                return false;

            _missedCount++;
            return true;
        }
    }

    /// <summary>Makes the next notification visible if there is room for it. Needs the lock.</summary>
    /// <param name="missed">Collects the notifications that "do not disturb" holds back.</param>
    private Entry? ShowNext(List<Entry> missed)
    {
        if (_current is not null)
            return null;

        while (_waiting.TryDequeue(out Entry? next, out _))
        {
            // "Do not disturb" may have started while it was waiting. Previously it still appeared.
            if (!next.IsImportant && IsMissed(refresh: false))
            {
                missed.Add(next);
                continue;
            }

            _current = next;

            // Each notification has its own timer. A late timer of an earlier one cannot close it.
            next.StartTimer(_timeProvider, () => Finish(next));
            return next;
        }

        return null;
    }

    private void Finish(Entry entry)
    {
        Entry? shown;
        List<Entry> missed = [];
        lock (_lock)
        {
            if (_current != entry)
                return;

            _current = null;
            entry.Complete(NotificationResult.Shown);
            shown = ShowNext(missed);
        }

        Report(shown, missed);
    }

    private void Cancel(Entry entry)
    {
        bool wasWaiting;
        lock (_lock)
        {
            wasWaiting = _waiting.Remove(entry, out _, out _);
            if (!wasWaiting)
            {
                // It stays visible for the rest of its time, but nobody waits for it anymore.
                entry.CompleteEarly();
            }
        }

        if (wasWaiting)
        {
            entry.Cancel();
            Changed?.Invoke();
        }
    }

    private void Report(Entry? shown)
    {
        if (shown is not null)
            _history.Add(shown.Message, NotificationOutcome.Shown);

        Changed?.Invoke();
    }

    private void Report(Entry? shown, List<Entry> missed)
    {
        foreach (Entry entry in missed)
        {
            _history.Add(entry.Message, NotificationOutcome.Missed);
            entry.Complete(NotificationResult.Hidden);
        }

        Report(shown);
    }

    private void ReportMissed()
    {
        int count;
        lock (_missedLock)
        {
            if (_doNotDisturb.IsActive)
                return;

            count = _missedCount;
            _missedCount = 0;
        }

        if (count > 0)
            Post(AppMessages.Create(Strings.MissedNotifications(count)));
    }

    /// <summary>A notification on its way through the center.</summary>
    private sealed class Entry(NotificationMessage message, TimeSpan displayTime, bool isImportant)
    {
        private readonly TaskCompletionSource<NotificationResult> _result =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private ITimer? _timer;
        private CancellationTokenRegistration _cancellation;

        public NotificationMessage Message { get; } = message;

        /// <summary>Gets a value indicating whether it is also shown during "do not disturb".</summary>
        public bool IsImportant { get; } = isImportant;

        public Task<NotificationResult> Result => _result.Task;

        public void StartTimer(TimeProvider timeProvider, Action onEnd) =>
            _timer = timeProvider.CreateTimer(_ => onEnd(), null, displayTime, Timeout.InfiniteTimeSpan);

        public void StopOn(Action onCancel, CancellationToken cancellationToken) =>
            _cancellation = cancellationToken.Register(onCancel);

        public void Complete(NotificationResult result)
        {
            _timer?.Dispose();
            _cancellation.Unregister();
            _result.TrySetResult(result);
        }

        public void CompleteEarly() => _result.TrySetResult(NotificationResult.Shown);

        public void Cancel()
        {
            _cancellation.Unregister();
            _result.TrySetCanceled(CancellationToken.None);
        }
    }
}
