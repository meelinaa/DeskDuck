using DeskDuck.Core.Common;

namespace DeskDuck.Core.Features.Movement;

/// <summary>
/// Lets the duck pick a random destination, walk there, wait for a random time and start again.
/// </summary>
/// <remarks>
/// Timer callbacks run on thread-pool threads while the user interface calls in from its own
/// thread. Every access to the state goes through one lock. Events are raised after the lock is
/// released, so a subscriber can safely call back into the controller. They are queued and raised
/// by one thread at a time. Otherwise a thread could be overtaken, and an outdated position would
/// be reported last.
/// </remarks>
public sealed class DuckMovementController : IDuckMovementController, IDisposable
{
    /// <summary>The time between two movement steps (about 60 per second).</summary>
    internal static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(16);

    /// <summary>The shortest wait after a check that found no destination.</summary>
    internal static readonly TimeSpan MinWaitWithoutWalk = TimeSpan.FromSeconds(1);

    /// <summary>Destinations closer than this are not worth a walk.</summary>
    private const double MinWalkDistance = 1;

    private readonly Lock _lock = new();
    private readonly LiveOptions<DuckOptions> _options;
    private readonly Random _random;
    private readonly DuckStateMachine _stateMachine = new();
    private readonly ITimer _walkTimer;
    private readonly ITimer _waitTimer;
    private readonly Queue<Change> _changes = new();

    private ScreenArea _area;
    private int _duckWidth;
    private int _duckHeight;
    private double _scale = 1;
    private bool _isStandingStill;

    private double _x;
    private double _y;
    private double _targetX;
    private double _targetY;

    private DuckState? _pendingState;
    private bool _positionPending;
    private bool _isRaisingEvents;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="DuckMovementController"/> class.
    /// </summary>
    /// <param name="options">Speed and waiting times.</param>
    /// <param name="timeProvider">The clock that drives the movement.</param>
    /// <param name="random">The source of destinations and waiting times; replaced in tests.</param>
    public DuckMovementController(
        LiveOptions<DuckOptions> options,
        TimeProvider timeProvider,
        Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _options = options;
        _random = random ?? Random.Shared;
        _stateMachine.OnStateChanged += OnTransition;
        _walkTimer = timeProvider.CreateTimer(
            _ => Update(MoveOneStep), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _waitTimer = timeProvider.CreateTimer(
            _ => Update(StartNextWalk), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <inheritdoc/>
    public event Action<DuckState>? StateChanged;

    /// <inheritdoc/>
    public event Action<int, int>? PositionChanged;

    /// <inheritdoc/>
    public bool IsStandingStill
    {
        get
        {
            lock (_lock)
            {
                return _isStandingStill;
            }
        }

        set => Update(() =>
        {
            bool wasStandingStill = _isStandingStill;
            _isStandingStill = value;

            if (value && IsWalking)
                _stateMachine.Fire(DuckTrigger.ReachDestination);
            else if (wasStandingStill && !value && _stateMachine.CurrentState == DuckState.Waiting)
                StartWaiting(); // The wait ended while it was standing still.
        });
    }

    /// <inheritdoc/>
    public void SetArea(ScreenArea area, int duckWidth, int duckHeight, double scale = 1) => Update(() =>
    {
        _area = area;
        _duckWidth = duckWidth;
        _duckHeight = duckHeight;
        _scale = scale;

        // The current destination may be outside the new area.
        if (IsWalking)
            _stateMachine.Fire(DuckTrigger.ReachDestination);
    });

    /// <inheritdoc/>
    public void Start(double currentX, double currentY) => Update(() =>
    {
        SetPosition(currentX, currentY);
        _stateMachine.Fire(DuckTrigger.Resume);
    });

    /// <inheritdoc/>
    public void Stop() => Update(() => _stateMachine.Fire(DuckTrigger.Stop));

    /// <inheritdoc/>
    public void Pause() => Update(() => _stateMachine.Fire(DuckTrigger.Hold));

    /// <inheritdoc/>
    public void Resume(double currentX, double currentY) => Update(() =>
    {
        _x = currentX;
        _y = currentY;
        _stateMachine.Fire(DuckTrigger.Release);
    });

    /// <inheritdoc/>
    public void TeleportTo(double x, double y) => Update(() =>
    {
        SetPosition(x, y);

        if (IsWalking)
            _stateMachine.Fire(DuckTrigger.ReachDestination);
        else if (_stateMachine.CurrentState == DuckState.Waiting)
            StartWaiting();
    });

    /// <summary>Stops both timers and releases them.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        _walkTimer.Dispose();
        _waitTimer.Dispose();
    }

    private bool IsWalking => _stateMachine.CurrentState is DuckState.WalkingLeft or DuckState.WalkingRight;

    /// <summary>Runs a change under the lock and raises the resulting events afterwards.</summary>
    private void Update(Action change)
    {
        lock (_lock)
        {
            if (_disposed)
                return;

            change();

            Change result = new(_positionPending ? (ToPixel(_x), ToPixel(_y)) : null, _pendingState);
            _pendingState = null;
            _positionPending = false;

            if (result == default)
                return;

            _changes.Enqueue(result);

            // The thread that is already raising events also raises these, in the right order.
            if (_isRaisingEvents)
                return;

            _isRaisingEvents = true;
        }

        RaiseEvents();
    }

    private void RaiseEvents()
    {
        try
        {
            while (TryGetNextChange(out Change change))
            {
                if (change.Position is { } position)
                    PositionChanged?.Invoke(position.X, position.Y);

                if (change.State is { } state)
                    StateChanged?.Invoke(state);
            }
        }
        catch
        {
            // A failing subscriber must not block all later events.
            lock (_lock)
            {
                _isRaisingEvents = false;
            }

            throw;
        }
    }

    private bool TryGetNextChange(out Change change)
    {
        lock (_lock)
        {
            // Checked and reset together, so no change can be added unnoticed in between.
            _isRaisingEvents = _changes.TryDequeue(out change);
            return _isRaisingEvents;
        }
    }

    private void OnTransition(DuckState state)
    {
        _pendingState = state;

        switch (state)
        {
            case DuckState.Waiting:
                StopTimer(_walkTimer);
                StartWaiting();
                break;
            case DuckState.WalkingLeft or DuckState.WalkingRight:
                StopTimer(_waitTimer);
                _walkTimer.Change(TickInterval, TickInterval);
                break;
            default:
                StopTimer(_walkTimer);
                StopTimer(_waitTimer);
                break;
        }
    }

    /// <param name="minimum">The shortest wait, regardless of the options.</param>
    private void StartWaiting(TimeSpan minimum = default)
    {
        DuckOptions options = _options.Value;
        int milliseconds = _random.Next(options.MinWaitSeconds * 1000, (options.MaxWaitSeconds * 1000) + 1);
        TimeSpan wait = TimeSpan.FromMilliseconds(milliseconds);
        _waitTimer.Change(wait < minimum ? minimum : wait, Timeout.InfiniteTimeSpan);
    }

    private void StartNextWalk()
    {
        // The duck may have been picked up after this callback was already queued. While it
        // stands still, it waits until that is turned off. Previously it checked again at once
        // with a waiting time of 0, about a million times in two seconds.
        if (_stateMachine.CurrentState != DuckState.Waiting || _isStandingStill)
            return;

        _targetX = _area.X + _random.Next(0, Math.Max(0, _area.Width - _duckWidth) + 1);
        _targetY = _area.Y + _random.Next(0, Math.Max(0, _area.Height - _duckHeight) + 1);

        // For example, the window of the duck is as large as the screen.
        if (DistanceToTarget() <= MinWalkDistance)
        {
            StartWaiting(MinWaitWithoutWalk);
            return;
        }

        _stateMachine.Fire(_targetX < _x ? DuckTrigger.StartWalkingLeft : DuckTrigger.StartWalkingRight);
    }

    private void MoveOneStep()
    {
        // A last tick can arrive after the duck was stopped or picked up.
        if (!IsWalking)
            return;

        double distance = DistanceToTarget();
        double speed = _options.Value.Speed * _scale;

        if (distance <= speed)
        {
            SetPosition(_targetX, _targetY);
            _stateMachine.Fire(DuckTrigger.ReachDestination);
            return;
        }

        SetPosition(
            _x + ((_targetX - _x) / distance * speed),
            _y + ((_targetY - _y) / distance * speed));
    }

    private double DistanceToTarget() => Math.Sqrt(Math.Pow(_targetX - _x, 2) + Math.Pow(_targetY - _y, 2));

    private void SetPosition(double x, double y)
    {
        _x = x;
        _y = y;
        _positionPending = true;
    }

    private static void StopTimer(ITimer timer) =>
        timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    // A plain cast rounds towards zero, which is the wrong direction left of or above the main monitor.
    private static int ToPixel(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    /// <summary>What subscribers have to be told after an update.</summary>
    private readonly record struct Change((int X, int Y)? Position, DuckState? State);
}
