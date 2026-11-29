using Stateless;

namespace DeskDuck.Core.Features.Movement;

/// <summary>
/// The duck's states and the allowed transitions between them.
/// Not thread-safe; <see cref="DuckMovementController"/> calls it under a lock.
/// </summary>
public sealed class DuckStateMachine
{
    private readonly StateMachine<DuckState, DuckTrigger> _machine;

    /// <summary>
    /// Initializes a new instance of the <see cref="DuckStateMachine"/> class.
    /// </summary>
    /// <param name="initialState">
    /// The first state. By default the duck is stopped, so nothing moves before it is started.
    /// </param>
    public DuckStateMachine(DuckState initialState = DuckState.Stopped)
    {
        _machine = new StateMachine<DuckState, DuckTrigger>(initialState);

        _machine.Configure(DuckState.Waiting)
            .Permit(DuckTrigger.StartWalkingLeft, DuckState.WalkingLeft)
            .Permit(DuckTrigger.StartWalkingRight, DuckState.WalkingRight)
            .Permit(DuckTrigger.Hold, DuckState.Held)
            .Permit(DuckTrigger.Stop, DuckState.Stopped);

        _machine.Configure(DuckState.WalkingLeft)
            .Permit(DuckTrigger.ReachDestination, DuckState.Waiting)
            .Permit(DuckTrigger.Hold, DuckState.Held)
            .Permit(DuckTrigger.Stop, DuckState.Stopped)
            .Permit(DuckTrigger.StartWalkingRight, DuckState.WalkingRight);

        _machine.Configure(DuckState.WalkingRight)
            .Permit(DuckTrigger.ReachDestination, DuckState.Waiting)
            .Permit(DuckTrigger.Hold, DuckState.Held)
            .Permit(DuckTrigger.Stop, DuckState.Stopped)
            .Permit(DuckTrigger.StartWalkingLeft, DuckState.WalkingLeft);

        _machine.Configure(DuckState.Held)
            .Permit(DuckTrigger.Release, DuckState.Waiting)
            .Permit(DuckTrigger.Stop, DuckState.Stopped);

        _machine.Configure(DuckState.Stopped)
            .Permit(DuckTrigger.Resume, DuckState.Waiting);

        _machine.OnTransitioned(transition => OnStateChanged?.Invoke(transition.Destination));
    }

    /// <summary>Raised with the new state after every transition.</summary>
    public event Action<DuckState>? OnStateChanged;

    /// <summary>Gets the current state.</summary>
    public DuckState CurrentState => _machine.State;

    /// <summary>Fires a trigger. Triggers that are not allowed in the current state are ignored.</summary>
    /// <param name="trigger">The trigger to fire.</param>
    public void Fire(DuckTrigger trigger)
    {
        if (_machine.CanFire(trigger))
            _machine.Fire(trigger);
    }
}
