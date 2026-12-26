using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Focus;

public sealed class FocusTimerTests : IDisposable
{
    private const string FocusStarted = "Fokuszeit: 20 Min. Bis zur Pause landen andere Meldungen im Verlauf.";

    private static readonly FocusOptions Plan = new()
    {
        FocusMinutes = 20,
        BreakMinutes = 5,
        LongBreakMinutes = 10,
        RoundsUntilLongBreak = 2,
    };

    private readonly FakeTimeProvider _time = new();
    private readonly FakeNotificationCenter _notifications = new();
    private readonly FakeDoNotDisturb _doNotDisturb = new();
    private readonly FocusTimer _timer;

    public FocusTimerTests() => _timer = new FocusTimer(_notifications, _doNotDisturb, _time);

    public void Dispose() => _timer.Dispose();

    [Fact]
    public void Start_BeginsAFocusPhase()
    {
        Assert.Equal(FocusPhase.Ready, _timer.State.Phase);

        _timer.Start(Plan);
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(
            new FocusState(FocusPhase.Focus, false, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(20), 0),
            _timer.State);
    }

    [Fact]
    public void WholeCycle_HasAShortAndALongBreak()
    {
        _timer.Start(Plan);
        Advance(20);
        AssertState(FocusPhase.ShortBreak, minutes: 5, rounds: 1);

        Advance(5);
        AssertState(FocusPhase.Ready, minutes: 0, rounds: 1);

        _timer.Start(Plan);
        Advance(20);
        AssertState(FocusPhase.LongBreak, minutes: 10, rounds: 2);

        Advance(10);
        AssertState(FocusPhase.Ready, minutes: 0, rounds: 0);

        Assert.Equal(
            [
                FocusStarted,
                "Kurze Pause: 5 Min. Zeit zum Durchatmen.",
                "Die Pause ist vorbei. Bereit für die nächste Runde?",
                FocusStarted,
                "Geschafft! Lange Pause: 10 Min.",
                "Die Pause ist vorbei. Bereit für die nächste Runde?",
            ],
            _notifications.Texts);

        // Also during "do not disturb", which is on while focusing.
        Assert.Equal(6, _notifications.Important.Count);
        Assert.All(_notifications.Posted, message => Assert.Equal(FocusTimer.Source, message.Source));
    }

    [Theory]
    [InlineData(true, "Fokuszeit: 20 Min. Bis zur Pause landen andere Meldungen im Verlauf.")]
    [InlineData(false, "Fokuszeit: 20 Min. Viel Erfolg!")]
    public void Start_AnnouncesTheFocusTime(bool doNotDisturb, string expected)
    {
        _timer.Start(Plan with { DoNotDisturb = doNotDisturb });

        NotificationMessage message = Assert.Single(_notifications.Important);
        Assert.Equal((expected, NotificationSeverity.Info), (message.DisplayText, message.Severity));
    }

    // Otherwise the summary of the missed notifications would be shown first, and the start of
    // the break only after it.
    [Fact]
    public void Announcements_ComeBeforeDoNotDisturbChanges()
    {
        List<string> callsWhenPosted = [];
        _notifications.OnPost = _ => callsWhenPosted.Add(string.Join(", ", _doNotDisturb.Calls));

        _timer.Start(Plan);
        Advance(20);

        Assert.Equal(["", "focus True"], callsWhenPosted);
        Assert.Equal(["focus True", "focus False"], _doNotDisturb.Calls);
    }

    [Fact]
    public void WithoutAStart_TheNextFocusPhaseDoesNotBegin()
    {
        _timer.Start(Plan);

        Advance(20);
        Advance(5);
        Advance(60);

        Assert.Equal(FocusPhase.Ready, _timer.State.Phase);
        Assert.Equal(3, _notifications.Posted.Count);
    }

    // Timers stop while the computer is asleep. The end of the phase must not move because of that.
    [Fact]
    public void AfterSleep_ThePhaseIsFinishedAtOnce()
    {
        _timer.Start(Plan);

        _time.AdjustTime(_time.GetUtcNow().AddHours(1));
        Assert.Equal(TimeSpan.Zero, _timer.State.Remaining);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(FocusPhase.ShortBreak, _timer.State.Phase);
    }

    [Fact]
    public void Pause_StopsTheTime()
    {
        _timer.Start(Plan);
        Advance(5);

        _timer.TogglePause();
        Advance(60);
        Assert.Equal(
            new FocusState(FocusPhase.Focus, true, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(20), 0),
            _timer.State);

        _timer.TogglePause();
        Advance(14);
        AssertState(FocusPhase.Focus, minutes: 1, rounds: 0);

        Advance(1);
        Assert.Equal(FocusPhase.ShortBreak, _timer.State.Phase);
    }

    [Fact]
    public void Skip_EndsAPhaseWithoutCountingIt()
    {
        _timer.Start(Plan);
        _timer.Skip();
        AssertState(FocusPhase.ShortBreak, minutes: 5, rounds: 0);

        _timer.Skip();
        AssertState(FocusPhase.Ready, minutes: 0, rounds: 0);

        _timer.Skip();
        AssertState(FocusPhase.Ready, minutes: 0, rounds: 0);

        // The break is announced, but a skipped break is not reported as over.
        Assert.Equal([FocusStarted, "Kurze Pause: 5 Min. Zeit zum Durchatmen."], _notifications.Texts);
    }

    [Fact]
    public void SkippingTheLongBreak_StartsCountingAgain()
    {
        FocusOptions plan = Plan with { RoundsUntilLongBreak = 1 };
        _timer.Start(plan);
        Advance(20);
        AssertState(FocusPhase.LongBreak, minutes: 10, rounds: 1);

        _timer.Skip();

        AssertState(FocusPhase.Ready, minutes: 0, rounds: 0);
    }

    [Fact]
    public void Reset_StopsEverything()
    {
        _timer.Start(Plan);
        Advance(20);

        _timer.Reset();
        Advance(60);

        AssertState(FocusPhase.Ready, minutes: 0, rounds: 0);
        Assert.Equal([FocusStarted, "Kurze Pause: 5 Min. Zeit zum Durchatmen."], _notifications.Texts);
    }

    [Fact]
    public void WhileItRuns_ASecondStartAndAPauseWithoutATimerDoNothing()
    {
        _timer.TogglePause();
        Assert.False(_timer.State.IsPaused);

        _timer.Start(Plan);
        Advance(5);
        _timer.Start(Plan with { FocusMinutes = 90 });

        AssertState(FocusPhase.Focus, minutes: 15, rounds: 0);
    }

    [Fact]
    public void DoNotDisturb_OnlyCoversTheFocusTime()
    {
        _timer.Start(Plan);
        _timer.TogglePause();
        _timer.TogglePause();
        Advance(20);
        _timer.Reset();

        Assert.Equal(
            ["focus True", "focus False", "focus True", "focus False"],
            _doNotDisturb.Calls);
    }

    // Previously the next second would have undone it when the user turned "do not disturb" off.
    [Fact]
    public void EachSecond_LeavesDoNotDisturbAlone()
    {
        _timer.Start(Plan);

        Advance(10);

        Assert.Equal(["focus True"], _doNotDisturb.Calls);
    }

    [Fact]
    public void DoNotDisturb_CanBeTurnedOff()
    {
        _timer.Start(Plan with { DoNotDisturb = false });
        Advance(20);

        Assert.Empty(_doNotDisturb.Calls);
    }

    [Fact]
    public void Changed_IsRaisedEverySecondWhileItRuns()
    {
        int changes = 0;
        _timer.Changed += () => changes++;

        _timer.Start(Plan);
        _time.Advance(TimeSpan.FromSeconds(1));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(3, changes);

        _timer.TogglePause();
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(4, changes);
    }

    [Fact]
    public void AfterDispose_NothingHappensAnymore()
    {
        _timer.Start(Plan);

        _timer.Dispose();
        _timer.Reset();
        Advance(60);

        Assert.Equal([FocusStarted], _notifications.Texts);
        Assert.Equal(FocusPhase.Focus, _timer.State.Phase);
    }

    private void Advance(int minutes) => _time.Advance(TimeSpan.FromMinutes(minutes));

    private void AssertState(FocusPhase phase, int minutes, int rounds)
    {
        FocusState state = _timer.State;
        Assert.Equal((phase, TimeSpan.FromMinutes(minutes), rounds), (state.Phase, state.Remaining, state.Rounds));
    }
}
