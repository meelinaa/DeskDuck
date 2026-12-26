using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskDuck.Core.Common;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.DoNotDisturb;

/// <summary>View model of the "do not disturb" controls. Create it on the user interface thread.</summary>
public sealed partial class DoNotDisturbViewModel : ObservableObject, IDisposable
{
    /// <summary>The longest time that can be entered.</summary>
    public const int MaxMinutes = 24 * 60;

    private readonly IDoNotDisturb _doNotDisturb;
    private readonly UiThread _uiThread = new();
    private bool _isUpdating;

    /// <summary>Initializes a new instance of the <see cref="DoNotDisturbViewModel"/> class.</summary>
    /// <param name="doNotDisturb">The service to control.</param>
    public DoNotDisturbViewModel(IDoNotDisturb doNotDisturb)
    {
        ArgumentNullException.ThrowIfNull(doNotDisturb);

        _doNotDisturb = doNotDisturb;
        _doNotDisturb.Changed += OnChanged;
        Update();
    }

    /// <summary>Gets or sets a value indicating whether notifications are held back.</summary>
    [ObservableProperty]
    public partial bool IsOn { get; set; }

    /// <summary>Gets or sets the explanation of the current state.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Gets or sets the minutes for the timer.</summary>
    [ObservableProperty]
    public partial double Minutes { get; set; } = 60;

    /// <summary>Explains a state. A new state without a text does not compile.</summary>
    /// <param name="state">The state.</param>
    public static string Explain(DoNotDisturbState state) => state switch
    {
        DoNotDisturbOff => Strings.DoNotDisturbOff,
        DoNotDisturbByUser(null) => Strings.DoNotDisturbOn,
        DoNotDisturbByUser({ } until) => Strings.DoNotDisturbUntil(until),
        DoNotDisturbByFocus => Strings.DoNotDisturbFocus,
        DoNotDisturbBySchedule(var until) => Strings.DoNotDisturbSchedule(until),
        DoNotDisturbByFullScreen => Strings.DoNotDisturbFullScreen,
    };

    /// <summary>Stops listening for changes.</summary>
    public void Dispose() => _doNotDisturb.Changed -= OnChanged;

    partial void OnIsOnChanged(bool value)
    {
        if (_isUpdating)
            return;

        if (value)
            _doNotDisturb.TurnOn();
        else
            _doNotDisturb.TurnOff();
    }

    /// <summary>Turns it on for a number of minutes, or for <see cref="Minutes"/> without a parameter.</summary>
    [RelayCommand]
    private void TurnOnFor(string? minutes)
    {
        double value = int.TryParse(minutes, out int parsed) ? parsed : Minutes;
        if (!double.IsNaN(value))
            _doNotDisturb.TurnOn(TimeSpan.FromMinutes(Math.Clamp(Math.Round(value), 1, MaxMinutes)));
    }

    private void OnChanged() => _uiThread.Run(Update);

    private void Update()
    {
        _isUpdating = true;
        IsOn = _doNotDisturb.IsActive;
        StatusText = Explain(_doNotDisturb.State);
        _isUpdating = false;
    }
}
