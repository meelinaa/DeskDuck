using CommunityToolkit.Mvvm.ComponentModel;

namespace DeskDuck.Core.Features.Settings;

/// <summary>A part of the settings window.</summary>
public abstract class SettingsSection : ObservableObject
{
    /// <summary>Shows the stored values.</summary>
    /// <param name="settings">The stored settings.</param>
    internal abstract void Load(UserSettings settings);

    /// <summary>Returns the settings with the changed values. All others keep their stored value.</summary>
    /// <param name="settings">The stored settings.</param>
    internal abstract UserSettings Apply(UserSettings settings);

    /// <summary>Checks the values.</summary>
    /// <returns>An explanation for the user, or <c>null</c> when everything is fine.</returns>
    internal virtual string? GetError() => null;

    /// <summary>Converts a number box value. An emptied number box reports NaN.</summary>
    /// <param name="value">The value.</param>
    /// <param name="min">The lowest allowed value.</param>
    /// <param name="max">The highest allowed value.</param>
    /// <param name="fallback">The value for an emptied number box.</param>
    protected static int ToWholeNumber(double value, int min, int max, int fallback) =>
        double.IsNaN(value) ? fallback : (int)Math.Clamp(Math.Round(value), min, max);
}
