using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Focus;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Focus;

public sealed class FocusCountdownViewModelTests : IDisposable
{
    private const string FocusColor = "#0067C0";
    private const string BreakColor = "#0F7B0F";

    private static readonly FocusOptions Plan = new() { FocusMinutes = 20, BreakMinutes = 5 };

    private readonly FakeTimeProvider _time = new();
    private readonly TestOptionsMonitor<FocusOptions> _monitor = new(new FocusOptions());
    private readonly LiveOptions<FocusOptions> _options;
    private readonly FocusTimer _timer;
    private readonly FocusCountdownViewModel _countdown;

    public FocusCountdownViewModelTests()
    {
        _options = _monitor.ToLiveOptions();
        _timer = new FocusTimer(new FakeNotificationCenter(), new FakeDoNotDisturb(), _time);
        _countdown = new FocusCountdownViewModel(_timer, _options);
    }

    public void Dispose()
    {
        _countdown.Dispose();
        _timer.Dispose();
        _options.Dispose();
    }

    [Fact]
    public void BeforeTheStart_NothingIsShown() => Assert.False(_countdown.IsVisible);

    [Fact]
    public void WhileFocusing_TheTimeCountsDown()
    {
        _timer.Start(Plan);
        AssertShown("20:00", "Fokus: noch 20:00", FocusColor, isPaused: false);

        _time.Advance(TimeSpan.FromSeconds(61));

        AssertShown("18:59", "Fokus: noch 18:59", FocusColor, isPaused: false);
    }

    [Fact]
    public void Pause_IsShownAndNamed()
    {
        _timer.Start(Plan);
        _time.Advance(TimeSpan.FromMinutes(1));

        _timer.TogglePause();

        AssertShown("19:00", "Fokus, angehalten: noch 19:00", FocusColor, isPaused: true);
    }

    [Fact]
    public void Breaks_HaveTheirOwnColorAndName()
    {
        _timer.Start(Plan);
        _time.Advance(TimeSpan.FromMinutes(20));
        AssertShown("5:00", "Kurze Pause: noch 5:00", BreakColor, isPaused: false);

        _timer.Reset();
        _timer.Start(Plan with { RoundsUntilLongBreak = 1 });
        _time.Advance(TimeSpan.FromMinutes(20));
        AssertShown("15:00", "Lange Pause: noch 15:00", BreakColor, isPaused: false);
    }

    [Fact]
    public void AfterTheEnd_NothingIsShown()
    {
        _timer.Start(Plan);
        _timer.Reset();

        Assert.False(_countdown.IsVisible);
    }

    // The choice is stored in the settings file. A change there applies at once, also while it runs.
    [Fact]
    public async Task TurnedOff_NothingIsShownUntilItIsTurnedOnAgain()
    {
        _timer.Start(Plan);

        _monitor.Reload(new FocusOptions { ShowCountdown = false });
        await Wait.UntilAsync(() => !_countdown.IsVisible, "the countdown is hidden");
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(_countdown.IsVisible);

        _monitor.Reload(new FocusOptions());
        await Wait.UntilAsync(() => _countdown.IsVisible, "the countdown is shown again");
        Assert.Equal("19:59", _countdown.TimeText);
    }

    [Fact]
    public void AfterDispose_ItNoLongerFollowsTheTimer()
    {
        _countdown.Dispose();

        _timer.Start(Plan);

        Assert.False(_countdown.IsVisible);
    }

    private void AssertShown(string time, string description, string color, bool isPaused)
    {
        Assert.True(_countdown.IsVisible);
        Assert.Equal(
            (time, description, color, isPaused),
            (_countdown.TimeText, _countdown.Description, _countdown.PhaseColorHex, _countdown.IsPaused));
    }
}
