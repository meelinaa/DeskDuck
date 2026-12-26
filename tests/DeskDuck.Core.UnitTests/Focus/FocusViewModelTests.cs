using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Settings;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Focus;

public sealed class FocusViewModelTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeSettingsRepository _settings = new();
    private readonly ListLogger<FocusViewModel> _logger = new();
    private readonly LiveOptions<FocusOptions> _options;
    private readonly FocusTimer _timer;
    private readonly FocusViewModel _viewModel;

    public FocusViewModelTests()
    {
        _options = LiveOptionsFactory.Create(new FocusOptions { FocusMinutes = 90, RoundsUntilLongBreak = 3 });
        _timer = new FocusTimer(new FakeNotificationCenter(), new FakeDoNotDisturb(), _time);
        _viewModel = new FocusViewModel(_timer, _options, _settings, _logger);
    }

    public void Dispose()
    {
        _viewModel.Dispose();
        _timer.Dispose();
        _options.Dispose();
    }

    [Fact]
    public void BeforeTheStart_ItShowsTheChosenLength()
    {
        Assert.Equal("1:30:00", _viewModel.TimeText);
        Assert.Equal("Bereit", _viewModel.PhaseText);
        Assert.Equal("Runde 0 von 3 geschafft", _viewModel.RoundsText);
        Assert.Equal(100, _viewModel.Progress);
        Assert.True(_viewModel.IsReady);

        _viewModel.FocusMinutes = 25;
        _viewModel.Rounds = 4;

        Assert.Equal("25:00", _viewModel.TimeText);
        Assert.Equal("Runde 0 von 4 geschafft", _viewModel.RoundsText);
    }

    [Fact]
    public void Preset_FillsInBothLengths()
    {
        _viewModel.ApplyPresetCommand.Execute("50/10");

        Assert.Equal((50, 10), (_viewModel.FocusMinutes, _viewModel.BreakMinutes));
        Assert.Equal("50:00", _viewModel.TimeText);
    }

    [Fact]
    public void WhileItRuns_TheTimeAndTheRingCountDown()
    {
        _viewModel.ApplyPresetCommand.Execute("50/10");
        _viewModel.StartCommand.Execute(null);
        Assert.Equal("50:00", _viewModel.TimeText);

        _time.Advance(TimeSpan.FromSeconds((50 * 60 / 2) + 1));

        Assert.Equal("24:59", _viewModel.TimeText);
        Assert.InRange(_viewModel.Progress, 49.9, 50);
        Assert.Equal("Fokus", _viewModel.PhaseText);
        Assert.True(_viewModel.IsRunning);
        Assert.False(_viewModel.IsBreak);
    }

    [Fact]
    public void Buttons_ControlTheTimer()
    {
        _viewModel.StartCommand.Execute(null);
        Assert.Equal("Pause", _viewModel.PauseText);

        _viewModel.TogglePauseCommand.Execute(null);
        Assert.Equal("Weiter", _viewModel.PauseText);

        _viewModel.SkipCommand.Execute(null);
        Assert.Equal("Kurze Pause", _viewModel.PhaseText);
        Assert.True(_viewModel.IsBreak);

        _viewModel.ResetCommand.Execute(null);
        Assert.True(_viewModel.IsReady);
    }

    [Fact]
    public void LongBreak_HasItsOwnName()
    {
        _viewModel.Rounds = 1;
        _viewModel.StartCommand.Execute(null);

        _time.Advance(TimeSpan.FromMinutes(90));

        Assert.Equal("Lange Pause", _viewModel.PhaseText);
        Assert.True(_viewModel.IsBreak);
    }

    [Fact]
    public void Start_SavesChangedLengthsOnly()
    {
        _settings.Stored = new UserSettings { Focus = _options.Value };

        _viewModel.StartCommand.Execute(null);
        Assert.Equal(0, _settings.SaveCount);

        _viewModel.ResetCommand.Execute(null);
        _viewModel.FocusMinutes = 45;
        _viewModel.DoNotDisturb = false;
        _viewModel.StartCommand.Execute(null);

        Assert.Equal(
            new FocusOptions { FocusMinutes = 45, RoundsUntilLongBreak = 3, DoNotDisturb = false },
            _settings.Stored.Focus);
    }

    // Unlike the lengths, it also applies while the timer runs. Opening the window saves nothing.
    [Fact]
    public void ShowCountdown_IsSavedAtOnceWithoutTheLengths()
    {
        Assert.True(_viewModel.ShowCountdown);
        _viewModel.FocusMinutes = 45;

        _viewModel.ShowCountdown = false;

        Assert.Equal(new FocusOptions { ShowCountdown = false }, _settings.Stored.Focus);
        Assert.Equal(1, _settings.SaveCount);

        _viewModel.StartCommand.Execute(null);
        Assert.Equal((45, false), (_settings.Stored.Focus.FocusMinutes, _settings.Stored.Focus.ShowCountdown));
    }

    [Fact]
    public void ShowCountdown_ThatCannotBeSaved_IsLogged()
    {
        _settings.Error = new SettingsException("The file is locked.");

        _viewModel.ShowCountdown = false;

        Assert.Equal(1, _logger.Count(LogLevel.Warning));
    }

    // An emptied number box reports NaN.
    [Fact]
    public void InvalidLengths_AreReplacedOrLimited()
    {
        _viewModel.FocusMinutes = double.NaN;
        _viewModel.BreakMinutes = -3;
        _viewModel.LongBreakMinutes = 1e6;
        _viewModel.Rounds = 99;

        _viewModel.StartCommand.Execute(null);

        Assert.Equal(
            new FocusOptions
            {
                FocusMinutes = 25,
                BreakMinutes = 1,
                LongBreakMinutes = FocusOptions.MaxMinutes,
                RoundsUntilLongBreak = 12,
            },
            _settings.Stored.Focus);
    }

    [Fact]
    public void WhenSavingFails_TheTimerRunsAnyway()
    {
        _settings.Error = new SettingsException("broken file");

        _viewModel.StartCommand.Execute(null);

        Assert.True(_viewModel.IsRunning);
        Assert.Equal(1, _logger.Count(LogLevel.Warning));
    }

    [Fact]
    public void WithoutItsWindow_TheTimerContinues()
    {
        _viewModel.StartCommand.Execute(null);

        _viewModel.Dispose();
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal("1:30:00", _viewModel.TimeText);
        Assert.Equal(TimeSpan.FromMinutes(89), _timer.State.Remaining);
    }
}
