using DeskDuck.Core.Common;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// Shows notifications one after the other and applies the sender rules and "do not disturb".
/// </summary>
/// <remarks>
/// One lock protects the state. Events, the history and "do not disturb" are only used after the
/// lock is released, so subscribers can safely call back.
/// </remarks>
public sealed class NotificationCenter : INotificationCenter, IDisposable
{
    private readonly Lock _lock = new();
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

        if (!isImportant && IsHeldBack(message, rule))
            return Task.FromResult(NotificationResult.Hidden);

        bool comesFirst = isImportant || rule?.Mode == SenderMode.Important;
        Entry entry = new(message, TimeSpan.FromSeconds(rule?.DisplaySeconds ?? options.DisplaySeconds));
        Entry? shown;
        lock (_lock)
        {
            // The app is closing, so nobody would see it anymore.
            if (_disposed)
                return Task.FromCanceled<NotificationResult>(new CancellationToken(canceled: true));

            _waiting.Enqueue(entry, (comesFirst ? 0 : 1, ++_lastNumber));
            shown = ShowNext();
        }

        entry.StopOn(() => Cancel(entry), cancellationToken);
        Report(shown);
        return entry.Result;
    }

    private bool IsHeldBack(NotificationMessage message, SenderRule? rule)
    {
        if (rule?.Mode == SenderMode.Muted)
        {
            _history.Add(message, NotificationOutcome.Muted);
            return true;
        }

        _doNotDisturb.Refresh();
        if (rule?.Mode == SenderMode.Important || !_doNotDisturb.IsActive)
            return false;

        Interlocked.Increment(ref _missedCount);
        _history.Add(message, NotificationOutcome.Missed);
        return true;
    }

    /// <summary>Makes the next notification visible if there is room for it. Needs the lock.</summary>
    private Entry? ShowNext()
    {
        if (_current is not null || !_waiting.TryDequeue(out Entry? next, out _))
            return null;

        _current = next;

        // Each notification has its own timer. A late timer of an earlier one cannot close it.
        next.StartTimer(_timeProvider, () => Finish(next));
        return next;
    }

    private void Finish(Entry entry)
    {
        Entry? shown;
        lock (_lock)
        {
            if (_current != entry)
                return;

            _current = null;
            entry.Complete(NotificationResult.Shown);
            shown = ShowNext();
        }

        Report(shown);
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

    private void ReportMissed()
    {
        if (_doNotDisturb.IsActive)
            return;

        int count = Interlocked.Exchange(ref _missedCount, 0);
        if (count > 0)
            Post(AppMessages.Create(Strings.MissedNotifications(count)));
    }

    /// <summary>A notification on its way through the center.</summary>
    private sealed class Entry(NotificationMessage message, TimeSpan displayTime)
    {
        private readonly TaskCompletionSource<NotificationResult> _result =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private ITimer? _timer;
        private CancellationTokenRegistration _cancellation;

        public NotificationMessage Message { get; } = message;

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
