using DeskDuck.Core.Features.Movement;

namespace DeskDuck.Core.UnitTests.Movement;

public sealed class DuckStateMachineTests
{
    /// <summary>Every allowed transition. All other combinations must be ignored.</summary>
    private static readonly Dictionary<(DuckState, DuckTrigger), DuckState> Allowed = new()
    {
        [(DuckState.Waiting, DuckTrigger.StartWalkingLeft)] = DuckState.WalkingLeft,
        [(DuckState.Waiting, DuckTrigger.StartWalkingRight)] = DuckState.WalkingRight,
        [(DuckState.Waiting, DuckTrigger.Hold)] = DuckState.Held,
        [(DuckState.Waiting, DuckTrigger.Stop)] = DuckState.Stopped,
        [(DuckState.WalkingLeft, DuckTrigger.ReachDestination)] = DuckState.Waiting,
        [(DuckState.WalkingLeft, DuckTrigger.StartWalkingRight)] = DuckState.WalkingRight,
        [(DuckState.WalkingLeft, DuckTrigger.Hold)] = DuckState.Held,
        [(DuckState.WalkingLeft, DuckTrigger.Stop)] = DuckState.Stopped,
        [(DuckState.WalkingRight, DuckTrigger.ReachDestination)] = DuckState.Waiting,
        [(DuckState.WalkingRight, DuckTrigger.StartWalkingLeft)] = DuckState.WalkingLeft,
        [(DuckState.WalkingRight, DuckTrigger.Hold)] = DuckState.Held,
        [(DuckState.WalkingRight, DuckTrigger.Stop)] = DuckState.Stopped,
        [(DuckState.Held, DuckTrigger.Release)] = DuckState.Waiting,
        [(DuckState.Held, DuckTrigger.Stop)] = DuckState.Stopped,
        [(DuckState.Stopped, DuckTrigger.Resume)] = DuckState.Waiting,
    };

    public static TheoryData<DuckState, DuckTrigger> AllCombinations()
    {
        TheoryData<DuckState, DuckTrigger> data = [];
        foreach (DuckState state in Enum.GetValues<DuckState>())
        {
            foreach (DuckTrigger trigger in Enum.GetValues<DuckTrigger>())
                data.Add(state, trigger);
        }

        return data;
    }

    [Fact]
    public void InitialState_IsStopped() =>
        Assert.Equal(DuckState.Stopped, new DuckStateMachine().CurrentState);

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void Fire_FollowsTheTransitionTable(DuckState state, DuckTrigger trigger)
    {
        DuckStateMachine machine = new(state);
        List<DuckState> reported = [];
        machine.OnStateChanged += reported.Add;

        machine.Fire(trigger);

        if (Allowed.TryGetValue((state, trigger), out DuckState expected))
        {
            Assert.Equal(expected, machine.CurrentState);
            Assert.Equal([expected], reported);
        }
        else
        {
            Assert.Equal(state, machine.CurrentState);
            Assert.Empty(reported);
        }
    }
}
