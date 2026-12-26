using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Common;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Focus;

/// <summary>
/// The remaining time of the focus timer above the character. It is only visible while the timer
/// runs, and it can be turned off. Create it on the user interface thread.
/// </summary>
public sealed partial class FocusCountdownViewModel : ObservableObject, IDisposable
{
    // The label is always white, so both colors are readable in the light and the dark theme.
    private const string FocusColor = "#0067C0";
    private const string BreakColor = "#0F7B0F";

    private readonly FocusTimer _timer;
    private readonly LiveOptions<FocusOptions> _options;
    private readonly UiThread _uiThread = new();
    private readonly CancellationTokenSource _stop = new();
    private bool _isEnabled;
    private bool _isDisposed;

    /// <summary>Initializes a new instance of the <see cref="FocusCountdownViewModel"/> class.</summary>
    /// <param name="timer">The focus timer.</param>
    /// <param name="options">Decides whether the time is shown.</param>
    public FocusCountdownViewModel(FocusTimer timer, LiveOptions<FocusOptions> options)
    {
        ArgumentNullException.ThrowIfNull(timer);
        ArgumentNullException.ThrowIfNull(options);

        _timer = timer;
        _options = options;

        // Taken together with the value, so a change right after it is not lost.
        OptionsSnapshot<FocusOptions> snapshot = options.Capture();
        _isEnabled = snapshot.Value.ShowCountdown;
        _timer.Changed += OnChanged;
        Update();
        _ = WatchOptionsAsync(snapshot.Changed);
    }

    /// <summary>Gets or sets a value indicating whether the time is shown.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; set; }

    /// <summary>Gets or sets the remaining time, for example 24:59.</summary>
    [ObservableProperty]
    public partial string TimeText { get; set; } = string.Empty;

    /// <summary>Gets or sets the phase and the time for screen readers.</summary>
    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the color of the phase: blue while focusing, green during a break.</summary>
    [ObservableProperty]
    public partial string PhaseColorHex { get; set; } = FocusColor;

    /// <summary>Gets or sets a value indicating whether the time is stopped.</summary>
    [ObservableProperty]
    public partial bool IsPaused { get; set; }

    /// <summary>Stops following the timer and the settings. It can be called more than once.</summary>
    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;
        _timer.Changed -= OnChanged;
        _stop.Cancel();
        _stop.Dispose();
    }

    private void OnChanged() => _uiThread.Run(Update);

    private async Task WatchOptionsAsync(Task changed)
    {
        CancellationToken stopping = _stop.Token;
        while (true)
        {
            await changed.WaitAsync(stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (stopping.IsCancellationRequested)
                return;

            OptionsSnapshot<FocusOptions> snapshot = _options.Capture();
            changed = snapshot.Changed;
            _uiThread.Run(() =>
            {
                _isEnabled = snapshot.Value.ShowCountdown;
                Update();
            });
        }
    }

    private void Update()
    {
        FocusState state = _timer.State;
        string phase = FocusTime.GetName(state.Phase);

        IsVisible = _isEnabled && state.Phase != FocusPhase.Ready;
        TimeText = FocusTime.Format(state.Remaining);
        IsPaused = state.IsPaused;
        PhaseColorHex = state.Phase is FocusPhase.ShortBreak or FocusPhase.LongBreak ? BreakColor : FocusColor;
        Description = state.IsPaused
            ? Strings.FocusCountdownPaused(phase, TimeText)
            : Strings.FocusCountdown(phase, TimeText);
    }
}
