using DeskDuck.Core.Common;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.DoNotDisturb;

public sealed class DoNotDisturbServiceTests : IDisposable
{
    private readonly FakeTimeProvider _time = TestTime.CreateClock("2026-11-30 12:00");
    private readonly MemoryStore<DoNotDisturbDocument> _store = new();
    private readonly FakeFullScreenDetector _fullScreen = new();
    private readonly TestOptionsMonitor<DoNotDisturbOptions> _monitor = new(new DoNotDisturbOptions());
    private readonly LiveOptions<DoNotDisturbOptions> _options;
    private readonly DoNotDisturbService _service;

    public DoNotDisturbServiceTests()
    {
        _options = _monitor.ToLiveOptions();
        _service = Create();
    }

    public void Dispose()
    {
        _service.Dispose();
        _options.Dispose();
    }

    [Fact]
    public void AtFirst_ItIsOff()
    {
        Assert.Equal(new DoNotDisturbOff(), _service.State);
        Assert.False(IsActive);
    }

    [Fact]
    public void User_CanTurnItOnAndOff()
    {
        int changes = 0;
        _service.Changed += () => changes++;

        _service.TurnOn();
        _service.Refresh();
        Assert.Equal(new DoNotDisturbByUser(null), _service.State);

        _time.Advance(TimeSpan.FromDays(3));
        _service.Refresh();
        Assert.True(IsActive);

        _service.TurnOff();
        Assert.False(IsActive);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Timer_EndsOnItsOwn()
    {
        _service.TurnOn(TimeSpan.FromMinutes(30));
        Assert.Equal(new DoNotDisturbByUser(TestTime.At("2026-11-30 12:30")), _service.State);

        _time.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromTicks(1));
        _service.Refresh();
        Assert.True(IsActive);

        _time.Advance(TimeSpan.FromTicks(1));
        _service.Refresh();
        Assert.False(IsActive);
        Assert.False(_store.Document.IsOn);
    }

    [Fact]
    public void NewTimer_ReplacesTheOldOne()
    {
        _service.TurnOn(TimeSpan.FromMinutes(120));
        _service.TurnOn(TimeSpan.FromMinutes(10));

        Assert.Equal(new DoNotDisturbByUser(TestTime.At("2026-11-30 12:10")), _service.State);
    }

    [Theory]
    [InlineData(null, 60 * 24, true)]
    [InlineData(30, 29, true)]
    [InlineData(30, 31, false)]
    public void ChoiceOfTheUser_SurvivesARestart(int? timerMinutes, int pauseMinutes, bool isActive)
    {
        _service.TurnOn(timerMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null);
        _time.Advance(TimeSpan.FromMinutes(pauseMinutes));

        using DoNotDisturbService restarted = Create();

        Assert.Equal(isActive, ((IDoNotDisturb)restarted).IsActive);
    }

    [Fact]
    public void OnlyChoicesOfTheUser_AreStored()
    {
        _service.SetFocus(true);
        _fullScreen.IsActive = true;
        _service.Refresh();
        Assert.Equal(0, _store.SaveCount);

        _service.TurnOn();
        _service.Refresh();
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public void FocusPhase_TurnsItOn()
    {
        _service.SetFocus(true);
        Assert.Equal(new DoNotDisturbByFocus(), _service.State);

        _service.SetFocus(false);
        Assert.False(IsActive);
    }

    [Fact]
    public void FullScreenApplication_TurnsItOnWhenAllowed()
    {
        _fullScreen.IsActive = true;
        _service.Refresh();
        Assert.Equal(new DoNotDisturbByFullScreen(), _service.State);

        _monitor.Reload(new DoNotDisturbOptions { DuringFullScreen = false });
        _service.Refresh();
        Assert.False(IsActive);
    }

    [Theory]
    [InlineData("22:00", "07:00", "21:59", false)]
    [InlineData("22:00", "07:00", "22:00", true)]
    [InlineData("22:00", "07:00", "03:00", true)]
    [InlineData("22:00", "07:00", "07:00", false)]
    [InlineData("12:00", "13:00", "12:30", true)]
    [InlineData("12:00", "13:00", "13:00", false)]
    public void QuietTime_CanEndOnTheNextDay(string start, string end, string now, bool isActive)
    {
        _monitor.Reload(CreateSchedule(start, end));
        _time.Advance(TestTime.At($"2026-12-01 {now}") - _time.GetUtcNow());

        _service.Refresh();

        Assert.Equal(isActive, IsActive);
    }

    [Theory]
    [InlineData("2026-12-01 23:00", "2026-12-02 07:00")]
    [InlineData("2026-12-02 01:00", "2026-12-02 07:00")]
    // Daylight saving time ends and starts in these nights.
    [InlineData("2027-03-27 23:00", "2027-03-28 07:00")]
    [InlineData("2027-10-30 23:00", "2027-10-31 07:00")]
    public void QuietTime_KnowsItsEnd(string now, string end)
    {
        _monitor.Reload(CreateSchedule("22:00", "07:00"));
        _time.Advance(TestTime.At(now) - _time.GetUtcNow());

        _service.Refresh();

        Assert.Equal(new DoNotDisturbBySchedule(TestTime.At(end)), _service.State);
    }

    // Otherwise, the switch would jump back immediately.
    [Fact]
    public void TurningOffAnAutomaticReason_LastsUntilTheReasonIsGone()
    {
        _fullScreen.IsActive = true;
        _service.Refresh();

        _service.TurnOff();
        _service.Refresh();
        Assert.False(IsActive);

        _fullScreen.IsActive = false;
        _service.Refresh();
        _fullScreen.IsActive = true;
        _service.Refresh();
        Assert.True(IsActive);
    }

    [Fact]
    public void TurningOff_AlsoEndsTheFocusReason()
    {
        _service.SetFocus(true);

        _service.TurnOff();

        Assert.False(IsActive);
    }

    [Fact]
    public void ChoiceOfTheUser_HidesOtherReasons()
    {
        _service.TurnOn(TimeSpan.FromMinutes(10));
        _service.SetFocus(true);
        _fullScreen.IsActive = true;
        _service.Refresh();
        Assert.IsType<DoNotDisturbByUser>(_service.State);

        _time.Advance(TimeSpan.FromMinutes(10));
        _service.Refresh();
        Assert.Equal(new DoNotDisturbByFocus(), _service.State);

        _service.SetFocus(false);
        Assert.Equal(new DoNotDisturbByFullScreen(), _service.State);
    }

    [Fact]
    public async Task RunningService_NoticesChangesOnItsOwn()
    {
        await _service.StartAsync(CancellationToken.None);
        _fullScreen.IsActive = true;

        await Wait.UntilAsync(
            () =>
            {
                _time.Advance(DoNotDisturbService.CheckInterval);
                return IsActive;
            },
            "the full-screen application was noticed");

        _monitor.Reload(new DoNotDisturbOptions { DuringFullScreen = false });
        await Wait.UntilAsync(() => !IsActive, "the changed options were noticed without waiting");
        await _service.StopAsync(CancellationToken.None);
        Assert.True(_service.ExecuteTask?.IsCompletedSuccessfully);
    }

    private static DoNotDisturbOptions CreateSchedule(string start, string end) => new()
    {
        ScheduleEnabled = true,
        ScheduleStart = TimeOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
        ScheduleEnd = TimeOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture),
    };

    private bool IsActive => ((IDoNotDisturb)_service).IsActive;

    private DoNotDisturbService Create() => new(_options, _fullScreen, _store, _time);

    private sealed class FakeFullScreenDetector : IFullScreenDetector
    {
        public bool IsActive { get; set; }

        public bool IsFullScreen() => IsActive;
    }
}
