using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Features.Focus;

/// <summary>View model of the focus timer. Create it on the user interface thread.</summary>
public sealed partial class FocusViewModel : ObservableObject, IDisposable
{
    private readonly FocusTimer _timer;
    private readonly ISettingsRepository _settings;
    private readonly ILogger<FocusViewModel> _logger;
    private readonly UiThread _uiThread = new();

    // Loading the stored values in the constructor is not a change by the user.
    private readonly bool _isLoaded;

    /// <summary>Initializes a new instance of the <see cref="FocusViewModel"/> class.</summary>
    /// <param name="timer">The timer to control.</param>
    /// <param name="options">The stored lengths.</param>
    /// <param name="settings">Stores changed lengths.</param>
    /// <param name="logger">The logger.</param>
    public FocusViewModel(
        FocusTimer timer,
        LiveOptions<FocusOptions> options,
        ISettingsRepository settings,
        ILogger<FocusViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(timer);
        ArgumentNullException.ThrowIfNull(options);

        _timer = timer;
        _settings = settings;
        _logger = logger;

        FocusOptions stored = options.Value;
        FocusMinutes = stored.FocusMinutes;
        BreakMinutes = stored.BreakMinutes;
        LongBreakMinutes = stored.LongBreakMinutes;
        Rounds = stored.RoundsUntilLongBreak;
        DoNotDisturb = stored.DoNotDisturb;
        ShowCountdown = stored.ShowCountdown;

        _timer.Changed += OnChanged;
        Update();
        _isLoaded = true;
    }

    /// <summary>Gets or sets the length of a focus phase.</summary>
    [ObservableProperty]
    public partial double FocusMinutes { get; set; }

    /// <summary>Gets or sets the length of a short break.</summary>
    [ObservableProperty]
    public partial double BreakMinutes { get; set; }

    /// <summary>Gets or sets the length of a long break.</summary>
    [ObservableProperty]
    public partial double LongBreakMinutes { get; set; }

    /// <summary>Gets or sets after how many focus phases there is a long break.</summary>
    [ObservableProperty]
    public partial double Rounds { get; set; }

    /// <summary>Gets or sets a value indicating whether notifications are held back while focusing.</summary>
    [ObservableProperty]
    public partial bool DoNotDisturb { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the remaining time is shown above the character.
    /// Unlike the lengths, it is saved at once, because it also applies while the timer runs.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowCountdown { get; set; }

    /// <summary>Gets or sets the remaining time as text.</summary>
    [ObservableProperty]
    public partial string TimeText { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the phase.</summary>
    [ObservableProperty]
    public partial string PhaseText { get; set; } = string.Empty;

    /// <summary>Gets or sets the finished rounds as text.</summary>
    [ObservableProperty]
    public partial string RoundsText { get; set; } = string.Empty;

    /// <summary>Gets or sets the remaining share of the phase from 0 to 100.</summary>
    [ObservableProperty]
    public partial double Progress { get; set; }

    /// <summary>Gets or sets a value indicating whether the timer is not running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    public partial bool IsReady { get; set; }

    /// <summary>Gets or sets a value indicating whether this is a break.</summary>
    [ObservableProperty]
    public partial bool IsBreak { get; set; }

    /// <summary>Gets or sets the text of the pause button.</summary>
    [ObservableProperty]
    public partial string PauseText { get; set; } = string.Empty;

    /// <summary>Gets a value indicating whether the timer is running or paused.</summary>
    public bool IsRunning => !IsReady;

    /// <summary>Stops listening. The timer continues, also without a window.</summary>
    public void Dispose() => _timer.Changed -= OnChanged;

    partial void OnFocusMinutesChanged(double value) => Update();

    partial void OnRoundsChanged(double value) => Update();

    partial void OnShowCountdownChanged(bool value)
    {
        if (!_isLoaded)
            return;

        try
        {
            UserSettings stored = _settings.Load();
            if (stored.Focus.ShowCountdown != value)
                _settings.Save(stored with { Focus = stored.Focus with { ShowCountdown = value } });
        }
        catch (SettingsException ex)
        {
            LogCountdownSaveFailed(ex);
        }
    }

    [RelayCommand]
    private void Start()
    {
        FocusOptions plan = CreatePlan();
        _timer.Start(plan);

        try
        {
            UserSettings stored = _settings.Load();
            if (stored.Focus != plan)
                _settings.Save(stored with { Focus = plan });
        }
        catch (SettingsException ex)
        {
            // The timer runs anyway. Only the next start uses the old lengths.
            LogSaveFailed(ex);
        }
    }

    [RelayCommand]
    private void TogglePause() => _timer.TogglePause();

    [RelayCommand]
    private void Skip() => _timer.Skip();

    [RelayCommand]
    private void Reset() => _timer.Reset();

    /// <summary>Fills in the usual lengths for a focus phase and a break.</summary>
    [RelayCommand]
    private void ApplyPreset(string preset)
    {
        string[] parts = preset.Split('/');
        FocusMinutes = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
        BreakMinutes = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
    }

    private static int ToMinutes(double value, int fallback) =>
        double.IsNaN(value) ? fallback : (int)Math.Clamp(Math.Round(value), 1, FocusOptions.MaxMinutes);

    private FocusOptions CreatePlan()
    {
        FocusOptions defaults = new();
        return new FocusOptions
        {
            FocusMinutes = ToMinutes(FocusMinutes, defaults.FocusMinutes),
            BreakMinutes = ToMinutes(BreakMinutes, defaults.BreakMinutes),
            LongBreakMinutes = ToMinutes(LongBreakMinutes, defaults.LongBreakMinutes),
            RoundsUntilLongBreak = Math.Min(ToMinutes(Rounds, defaults.RoundsUntilLongBreak), 12),
            DoNotDisturb = DoNotDisturb,
            ShowCountdown = ShowCountdown,
        };
    }

    private void OnChanged() => _uiThread.Run(Update);

    private void Update()
    {
        FocusState state = _timer.State;
        FocusOptions plan = CreatePlan();

        IsReady = state.Phase == FocusPhase.Ready;
        IsBreak = state.Phase is FocusPhase.ShortBreak or FocusPhase.LongBreak;
        TimeText = FocusTime.Format(IsReady ? TimeSpan.FromMinutes(plan.FocusMinutes) : state.Remaining);
        Progress = IsReady ? 100 : 100 * state.Remaining / state.Total;
        RoundsText = Strings.FocusRounds(state.Rounds, plan.RoundsUntilLongBreak);
        PauseText = state.IsPaused ? Strings.Continue : Strings.Pause;
        PhaseText = FocusTime.GetName(state.Phase);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The lengths of the focus timer could not be saved")]
    private partial void LogSaveFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The choice to show the remaining time could not be saved")]
    private partial void LogCountdownSaveFailed(Exception exception);
}
