using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Focus;

/// <summary>What the focus timer is doing.</summary>
public enum FocusPhase
{
    /// <summary>It is not running.</summary>
    Ready,

    /// <summary>The user is working.</summary>
    Focus,

    /// <summary>A short break.</summary>
    ShortBreak,

    /// <summary>A long break after several focus phases.</summary>
    LongBreak,
}

/// <summary>The state of the focus timer at one point in time.</summary>
/// <param name="Phase">The current phase.</param>
/// <param name="IsPaused">Whether the time is stopped.</param>
/// <param name="Remaining">The remaining time of the phase.</param>
/// <param name="Total">The whole length of the phase.</param>
/// <param name="Rounds">How many focus phases were finished since the last long break.</param>
public readonly record struct FocusState(
    FocusPhase Phase,
    bool IsPaused,
    TimeSpan Remaining,
    TimeSpan Total,
    int Rounds);

/// <summary>
/// A timer for focused work with breaks. A break starts on its own after a focus phase. The next
/// focus phase starts when the user is ready. All members are thread-safe.
/// </summary>
public sealed class FocusTimer : IDisposable
{
    /// <summary>The sender of the notifications.</summary>
    public const string Source = "Focus";

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    private readonly Lock _lock = new();
    private readonly INotificationCenter _notifications;
    private readonly IDoNotDisturb _doNotDisturb;
    private readonly TimeProvider _timeProvider;
    private readonly ITimer _timer;

    private FocusOptions _plan = new();
    private FocusPhase _phase;
    private TimeSpan _total;
    private int _rounds;
    private bool _wasFocusing;
    private bool _disposed;

    // The end is a point in time, so the timer is still right after the computer was asleep.
    private DateTimeOffset _end;
    private TimeSpan? _pausedWith;

    /// <summary>Initializes a new instance of the <see cref="FocusTimer"/> class.</summary>
    /// <param name="notifications">Announces the end of a phase.</param>
    /// <param name="doNotDisturb">Holds back notifications during a focus phase.</param>
    /// <param name="timeProvider">The clock.</param>
    public FocusTimer(
        INotificationCenter notifications,
        IDoNotDisturb doNotDisturb,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _notifications = notifications;
        _doNotDisturb = doNotDisturb;
        _timeProvider = timeProvider;
        _timer = timeProvider.CreateTimer(_ => Tick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Raised every second while the timer runs, and after every change.</summary>
    public event Action? Changed;

    /// <summary>Gets the current state.</summary>
    public FocusState State
    {
        get
        {
            lock (_lock)
            {
                if (_phase == FocusPhase.Ready)
                    return new FocusState(_phase, false, TimeSpan.Zero, TimeSpan.Zero, _rounds);

                TimeSpan remaining = _pausedWith ?? _end - _timeProvider.GetUtcNow();
                return new FocusState(
                    _phase,
                    _pausedWith is not null,
                    TimeSpan.FromTicks(Math.Max(0, remaining.Ticks)),
                    _total,
                    _rounds);
            }
        }
    }

    /// <summary>Starts a focus phase.</summary>
    /// <param name="plan">The lengths of the phases. They apply until the next start.</param>
    public void Start(FocusOptions plan) => Update(() =>
    {
        if (_phase != FocusPhase.Ready)
            return;

        _plan = plan;
        Begin(FocusPhase.Focus);
    });

    /// <summary>Stops the time, or lets it continue.</summary>
    public void TogglePause() => Update(() =>
    {
        if (_phase == FocusPhase.Ready)
            return;

        if (_pausedWith is { } remaining)
        {
            _end = _timeProvider.GetUtcNow() + remaining;
            _pausedWith = null;
            _timer.Change(TickInterval, TickInterval);
        }
        else
        {
            _pausedWith = _end - _timeProvider.GetUtcNow();
            StopTimer();
        }
    });

    /// <summary>Ends the current phase early. A skipped focus phase does not count as finished.</summary>
    public void Skip() => Update(() =>
    {
        if (_phase == FocusPhase.Focus)
            Begin(FocusPhase.ShortBreak);
        else
            Reset(_phase == FocusPhase.LongBreak ? 0 : _rounds);
    });

    /// <summary>Stops the timer and starts counting from the beginning.</summary>
    public void Reset() => Update(() => Reset(0));

    /// <summary>Stops the timer.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        _timer.Dispose();
    }

    private void Tick()
    {
        FocusPhase finished = FocusPhase.Ready;
        Update(() =>
        {
            // A last tick can arrive after the timer was paused or stopped.
            if (_phase == FocusPhase.Ready || _pausedWith is not null || _end > _timeProvider.GetUtcNow())
                return;

            finished = _phase;
            Finish();
        });

        Announce(finished);
    }

    private void Finish()
    {
        if (_phase != FocusPhase.Focus)
        {
            Reset(_phase == FocusPhase.LongBreak ? 0 : _rounds);
            return;
        }

        _rounds++;
        Begin(_rounds >= _plan.RoundsUntilLongBreak ? FocusPhase.LongBreak : FocusPhase.ShortBreak);
    }

    private void Announce(FocusPhase finished)
    {
        string? text = finished switch
        {
            FocusPhase.Focus => Strings.FocusFinished(State.Total.TotalMinutes),
            FocusPhase.ShortBreak or FocusPhase.LongBreak => Strings.BreakFinished,
            _ => null,
        };

        if (text is not null)
        {
            _notifications.Post(
                AppMessages.Create(Source, Strings.FocusTimer, text, NotificationSeverity.Success),
                isImportant: true);
        }
    }

    private void Update(Action change)
    {
        bool isFocusing;
        bool hasFocusChanged;
        lock (_lock)
        {
            if (_disposed)
                return;

            change();
            isFocusing = _phase == FocusPhase.Focus && _pausedWith is null && _plan.DoNotDisturb;
            hasFocusChanged = isFocusing != _wasFocusing;
            _wasFocusing = isFocusing;
        }

        // Only after a change. Otherwise the next tick would undo it when the user turns
        // "do not disturb" off during a focus phase.
        if (hasFocusChanged)
            _doNotDisturb.SetFocus(isFocusing);

        Changed?.Invoke();
    }

    private void Begin(FocusPhase phase)
    {
        _phase = phase;
        _total = GetLength(phase);
        _end = _timeProvider.GetUtcNow() + _total;
        _pausedWith = null;
        _timer.Change(TickInterval, TickInterval);
    }

    private void Reset(int rounds)
    {
        _phase = FocusPhase.Ready;
        _rounds = rounds;
        _pausedWith = null;
        StopTimer();
    }

    private void StopTimer() => _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    private TimeSpan GetLength(FocusPhase phase) => TimeSpan.FromMinutes(phase switch
    {
        FocusPhase.ShortBreak => _plan.BreakMinutes,
        FocusPhase.LongBreak => _plan.LongBreakMinutes,
        _ => _plan.FocusMinutes,
    });
}
