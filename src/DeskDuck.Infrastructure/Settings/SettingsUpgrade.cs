using DeskDuck.Core.Features.Settings;
using DeskDuck.Infrastructure.Configuration;

namespace DeskDuck.Infrastructure.Settings;

/// <summary>Updates the settings file of an earlier version before the app reads it.</summary>
public static class SettingsUpgrade
{
    /// <summary>
    /// Removes values that are the same as the defaults and encrypts passwords and keys. A file
    /// that cannot be read stays as it is. The app reports the problem when it reads the file.
    /// </summary>
    /// <param name="paths">The files used by the application.</param>
    /// <returns>The problem, or <c>null</c> after a success.</returns>
    public static Exception? Run(AppPaths paths)
    {
        try
        {
            new JsonSettingsRepository(paths, new SecretProtector()).Upgrade();
            return null;
        }
        catch (SettingsException ex)
        {
            return ex;
        }
    }
}
