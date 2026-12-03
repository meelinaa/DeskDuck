using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Movement;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Movement;

public sealed class DuckMovementControllerTests : IDisposable
{
    private const int WaitMilliseconds = 5000;
    private const int DuckSize = 100;

    private static readonly ScreenArea Screen = new(0, 0, 1920, 1080);

    private readonly FakeTimeProvider _time = new();
    private readonly TestOptionsMonitor<DuckOptions> _monitor =
        new(new DuckOptions { Speed = 5, MinWaitSeconds = 5, MaxWaitSeconds = 15 });

    private readonly LiveOptions<DuckOptions> _options;
    private readonly List<DuckState> _states = [];
    private readonly List<(int X, int Y)> _positions = [];
    private DuckMovementController? _controller;

    public DuckMovementControllerTests() => _options = _monitor.ToLiveOptions();

    public void Dispose()
    {
        _controller?.Dispose();
        _options.Dispose();
    }

    // Previously the movement already began when the screen size was set.
    [Fact]
    public void BeforeStart_TheDuckDoesNotMove()
    {
        Create(new ScriptedRandom(WaitMilliseconds, 500, 500));

        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.Empty(_states);
        Assert.Empty(_positions);
    }

    [Fact]
    public void Start_ReportsThePositionAndWaits()
    {
        Create(new ScriptedRandom(WaitMilliseconds)).Start(100, 200);

        Assert.Equal([(100, 200)], _positions);
        Assert.Equal([DuckState.Waiting], _states);
    }

    [Theory]
    [InlineData(500, DuckState.WalkingRight)]
    [InlineData(50, DuckState.WalkingLeft)]
    public void AfterWaiting_WalksTowardsTheTarget(int targetX, DuckState expected)
    {
        Create(new ScriptedRandom(WaitMilliseconds, targetX, 200)).Start(100, 200);

        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));

        Assert.Equal(expected, _states[^1]);
    }

    [Fact]
    public void Walking_MovesBySpeedAndStopsExactlyAtTheTarget()
    {
        Create(new ScriptedRandom(WaitMilliseconds, 112, 200, WaitMilliseconds)).Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));

        Tick(5);

        Assert.Equal([(100, 200), (105, 200), (110, 200), (112, 200)], _positions);
        Assert.Equal(DuckState.Waiting, _states[^1]);
    }

    [Fact]
    public void Walking_AppliesAChangedSpeedImmediately()
    {
        Create(new ScriptedRandom(WaitMilliseconds, 500, 200)).Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));
        Tick(1);

        _monitor.Reload(_options.Value with { Speed = 20 });
        Tick(1);

        Assert.Equal((125, 200), _positions[^1]);
    }

    // Previously the duck walked only half as far on a monitor with a scaling of 200 %.
    [Theory]
    [InlineData(1, 105)]
    [InlineData(1.5, 108)]
    [InlineData(2, 110)]
    public void Walking_UsesTheScalingOfTheMonitor(double scale, int expectedX)
    {
        DuckMovementController controller = Create(new ScriptedRandom(WaitMilliseconds, 500, 200));
        controller.SetArea(Screen, DuckSize, DuckSize, scale);
        controller.Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));

        Tick(1);

        Assert.Equal((expectedX, 200), _positions[^1]);
    }

    [Fact]
    public void StandingStill_EndsTheWalkUntilItIsTurnedOff()
    {
        DuckMovementController controller = Create(
            new ScriptedRandom(WaitMilliseconds, 500, 200, WaitMilliseconds, WaitMilliseconds, 500, 200));
        controller.Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));

        controller.IsStandingStill = true;
        Assert.True(controller.IsStandingStill);
        Assert.Equal(DuckState.Waiting, _states[^1]);

        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));
        Assert.Equal(DuckState.Waiting, _states[^1]);

        controller.IsStandingStill = false;
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));
        Assert.Equal(DuckState.WalkingRight, _states[^1]);
    }

    // Previously it checked again at once with a waiting time of 0, about a million times in two
    // seconds, and kept several cores busy.
    [Fact]
    public void StandingStill_WithoutWaitingTime_DoesNotCheckAgain()
    {
        _monitor.Reload(new DuckOptions { Speed = 5, MinWaitSeconds = 0, MaxWaitSeconds = 0 });
        ScriptedRandom random = new() { MaxCalls = 100 };
        DuckMovementController controller = Create(random);
        controller.IsStandingStill = true;
        controller.Start(100, 200);

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(random.Ranges);

        // The scripted destination is the top left corner.
        controller.IsStandingStill = false;
        _time.Advance(TimeSpan.Zero);
        Assert.Equal(DuckState.WalkingLeft, _states[^1]);
    }

    // The window of the duck is as large as the screen, so there is no other destination.
    [Fact]
    public void WithoutAnotherDestination_ChecksOncePerSecond()
    {
        _monitor.Reload(new DuckOptions { Speed = 5, MinWaitSeconds = 0, MaxWaitSeconds = 0 });
        ScriptedRandom random = new() { MaxCalls = 100 };
        DuckMovementController controller = Create(random);
        controller.SetArea(new ScreenArea(0, 0, DuckSize, DuckSize), DuckSize, DuckSize);
        controller.Start(0, 0);

        // In small steps, so a shorter wait would cause more checks.
        for (int step = 0; step < 30; step++)
            _time.Advance(DuckMovementController.MinWaitWithoutWalk / 10);

        // Checked at the start and after each of the 3 seconds. A destination has two coordinates,
        // and each check is followed by a wait.
        Assert.Equal(1 + (4 * 3), random.Ranges.Count);
        Assert.Equal([DuckState.Waiting], _states);
    }

    // Previously each call created another timer, so the duck got faster every time.
    [Fact]
    public void SetArea_CalledRepeatedly_DoesNotChangeTheSpeed()
    {
        DuckMovementController controller = Create(new ScriptedRandom(WaitMilliseconds, 500, 200));
        controller.SetArea(Screen, DuckSize, DuckSize);
        controller.SetArea(Screen, DuckSize, DuckSize);
        controller.Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));

        Tick(1);

        Assert.Equal((105, 200), _positions[^1]);
    }

    [Fact]
    public void SetArea_WhileWalking_DropsTheOldTarget()
    {
        DuckMovementController controller = Create(
            new ScriptedRandom(WaitMilliseconds, 500, 200, WaitMilliseconds));
        controller.Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));

        controller.SetArea(new ScreenArea(0, 0, 300, 300), DuckSize, DuckSize);

        Assert.Equal(DuckState.Waiting, _states[^1]);
    }

    // Previously the origin of the monitor was ignored, so the duck walked on the wrong one.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1920, 0)]
    [InlineData(-2560, -300)]
    public void Walking_StaysOnItsMonitor(int originX, int originY)
    {
        ScreenArea area = new(originX, originY, 800, 600);
        _monitor.Reload(new DuckOptions { Speed = 50, MinWaitSeconds = 1, MaxWaitSeconds = 1 });
        DuckMovementController controller = Create(new Random(42));
        controller.SetArea(area, DuckSize, DuckSize);
        controller.Start(originX + 10, originY + 10);

        Tick(5000);

        Assert.True(_positions.Distinct().Count() > 50, "The duck did not walk around.");
        Assert.All(_positions, position =>
        {
            Assert.InRange(position.X, area.X, area.X + area.Width - DuckSize);
            Assert.InRange(position.Y, area.Y, area.Y + area.Height - DuckSize);
        });
    }

    [Fact]
    public void Walking_WhenTheDuckIsLargerThanTheArea_StaysAtTheOrigin()
    {
        DuckMovementController controller = Create(new Random(42));
        controller.SetArea(new ScreenArea(10, 20, 50, 50), DuckSize, DuckSize);
        controller.Start(10, 20);

        Tick(5000);

        Assert.Equal([(10, 20)], _positions);
    }

    // Previously the duck could wait almost one second longer than configured.
    [Fact]
    public void Waiting_UsesExactlyTheConfiguredRange()
    {
        ScriptedRandom random = new(15_000, 500, 200);
        Create(random).Start(100, 200);

        Assert.Equal((5000, 15_001), random.Ranges[0]);

        _time.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(DuckState.WalkingRight, _states[^1]);
    }

    // Previously the picture flickered, because the duck took a fake step to the left.
    [Fact]
    public void Waiting_WhenTheTargetIsTheCurrentPosition_JustWaitsAgain()
    {
        Create(new ScriptedRandom(WaitMilliseconds, 100, 200, WaitMilliseconds, 500, 200)).Start(100, 200);

        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));
        Assert.Equal([DuckState.Waiting], _states);

        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));
        Assert.Equal(DuckState.WalkingRight, _states[^1]);
    }

    [Fact]
    public void Pause_WhileWalking_FreezesTheDuck()
    {
        DuckMovementController controller = Create(new ScriptedRandom(WaitMilliseconds, 500, 200));
        controller.Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));
        Tick(1);

        controller.Pause();
        int positionsBefore = _positions.Count;
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(DuckState.Held, _states[^1]);
        Assert.Equal(positionsBefore, _positions.Count);
    }

    [Fact]
    public void Resume_ContinuesFromTheNewPosition()
    {
        DuckMovementController controller = Create(
            new ScriptedRandom(WaitMilliseconds, WaitMilliseconds, 800, 600));
        controller.Start(100, 200);
        controller.Pause();

        controller.Resume(700, 600);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));
        Tick(1);

        Assert.Equal((705, 600), _positions[^1]);
    }

    [Fact]
    public void Stop_EndsTheMovementUntilTheNextStart()
    {
        DuckMovementController controller = Create(
            new ScriptedRandom(WaitMilliseconds, WaitMilliseconds, 500, 200));
        controller.Start(100, 200);

        controller.Stop();
        controller.Pause();
        controller.Resume(100, 200);
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(DuckState.Stopped, _states[^1]);

        controller.Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));
        Assert.Equal(DuckState.WalkingRight, _states[^1]);
    }

    [Fact]
    public void TeleportTo_WhileWalking_MovesAtOnceAndWaits()
    {
        DuckMovementController controller = Create(
            new ScriptedRandom(WaitMilliseconds, 500, 200, WaitMilliseconds));
        controller.Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds));

        controller.TeleportTo(900, 400);

        Assert.Equal((900, 400), _positions[^1]);
        Assert.Equal(DuckState.Waiting, _states[^1]);
    }

    [Fact]
    public void TeleportTo_WhileWaiting_RestartsTheWaitWithoutChangingTheState()
    {
        DuckMovementController controller = Create(
            new ScriptedRandom(WaitMilliseconds, WaitMilliseconds, 500, 200));
        controller.Start(100, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds - 1));

        controller.TeleportTo(300, 200);
        _time.Advance(TimeSpan.FromMilliseconds(WaitMilliseconds - 1));
        Assert.Equal([DuckState.Waiting], _states);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(DuckState.WalkingRight, _states[^1]);
    }

    [Fact]
    public void TeleportTo_WhileStopped_OnlyMoves()
    {
        Create(new ScriptedRandom()).TeleportTo(300, 400);

        Assert.Equal([(300, 400)], _positions);
        Assert.Empty(_states);
    }

    // A cast to int would give -10 here, which is one pixel too far to the right.
    [Fact]
    public void Positions_LeftOfTheMainMonitor_AreRoundedCorrectly()
    {
        Create(new ScriptedRandom()).TeleportTo(-10.6, -0.4);

        Assert.Equal([(-11, 0)], _positions);
    }

    [Fact]
    public void Events_AreRaisedOutsideTheLock()
    {
        DuckMovementController controller = Create(new ScriptedRandom(WaitMilliseconds));
        bool finished = false;

        // If the lock were still held here, the other thread could not call the controller.
        controller.PositionChanged += (_, _) =>
            finished = Task.Run(controller.Pause).Wait(TimeSpan.FromSeconds(5));

        controller.Start(100, 200);

        Assert.True(finished, "The call from another thread was blocked.");
    }

    // Previously a thread could be overtaken after it had released the lock. The outdated position
    // was reported last, and the window stayed in the wrong place.
    [Fact]
    public async Task Events_AreRaisedInTheOrderOfTheChanges()
    {
        using ManualResetEventSlim firstStarted = new();
        using ManualResetEventSlim secondDone = new();
        using DuckMovementController controller = new(_options, _time);
        List<int> seen = [];

        // Holds back the first event from the next subscriber until the second change is done.
        controller.PositionChanged += (x, _) =>
        {
            if (x != 1)
                return;

            firstStarted.Set();
            secondDone.Wait(Wait.Timeout);
        };
        controller.PositionChanged += (x, _) => seen.Add(x);

        Task first = Task.Run(() => controller.TeleportTo(1, 1));
        Assert.True(firstStarted.Wait(Wait.Timeout));
        controller.TeleportTo(2, 2);
        secondDone.Set();
        await first.WaitAsync(Wait.Timeout);

        Assert.Equal([1, 2], seen);
    }

    [Fact]
    public void FailingSubscriber_DoesNotBlockLaterEvents()
    {
        DuckMovementController controller = Create(new ScriptedRandom());
        bool fail = true;
        controller.PositionChanged += (_, _) =>
        {
            if (fail)
                throw new InvalidOperationException("subscriber");
        };
        Assert.Throws<InvalidOperationException>(() => controller.TeleportTo(1, 1));

        fail = false;
        controller.TeleportTo(2, 2);

        Assert.Equal([(1, 1), (2, 2)], _positions);
    }

    [Fact]
    public async Task ConcurrentCalls_KeepAConsistentState()
    {
        using DuckMovementController controller = new(_options, TimeProvider.System, new Random(1));
        controller.SetArea(Screen, DuckSize, DuckSize);

        Task[] callers = [.. Enumerable.Range(0, 8).Select(number => Task.Run(() =>
        {
            for (int i = 0; i < 500; i++)
            {
                controller.Start(number, i);
                controller.Pause();
                controller.TeleportTo(i, number);
                controller.Resume(i, i);
                controller.Stop();
            }
        }))];
        await Task.WhenAll(callers);

        DuckState? last = null;
        controller.StateChanged += state => last = state;
        controller.Start(1, 1);
        Assert.Equal(DuckState.Waiting, last);
    }

    [Fact]
    public void Dispose_EndsTheMovement()
    {
        DuckMovementController controller = Create(new ScriptedRandom(WaitMilliseconds, 500, 200));
        controller.Start(100, 200);

        controller.Dispose();
        _time.Advance(TimeSpan.FromMinutes(1));
        controller.Start(5, 5);

        Assert.Equal([(100, 200)], _positions);
    }

    private DuckMovementController Create(Random random)
    {
        _controller = new DuckMovementController(_options, _time, random);
        _controller.StateChanged += _states.Add;
        _controller.PositionChanged += (x, y) => _positions.Add((x, y));
        _controller.SetArea(Screen, DuckSize, DuckSize);
        return _controller;
    }

    /// <summary>
    /// Advances the clock in small steps. One large step would not work: timers started along the
    /// way would only begin at its end.
    /// </summary>
    private void Tick(int count)
    {
        for (int i = 0; i < count; i++)
            _time.Advance(DuckMovementController.TickInterval);
    }
}
