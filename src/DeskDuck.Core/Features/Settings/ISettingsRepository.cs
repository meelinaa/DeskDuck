namespace DeskDuck.Core.Features.Settings;

/// <summary>Loads and saves the settings that the user can edit.</summary>
public interface ISettingsRepository
{
    /// <summary>Loads the settings. Values the user has not set come from the shipped defaults.</summary>
    /// <exception cref="SettingsException">The settings cannot be read.</exception>
    UserSettings Load();

    /// <summary>
    /// Saves the settings and leaves every other part of the stored configuration unchanged.
    /// Nothing is written when the existing configuration cannot be read.
    /// </summary>
    /// <param name="settings">The settings to save.</param>
    /// <exception cref="SettingsException">The settings cannot be saved.</exception>
    void Save(UserSettings settings);
}
