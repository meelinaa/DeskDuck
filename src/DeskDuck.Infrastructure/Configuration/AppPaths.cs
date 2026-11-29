namespace DeskDuck.Infrastructure.Configuration;

/// <summary>The files used by the application.</summary>
/// <param name="DefaultSettingsFile">The shipped settings. The application never changes them.</param>
/// <param name="UserSettingsFile">The user's settings. They survive updates of the application.</param>
/// <param name="LogFile">The log file. The current date is added to its name.</param>
public sealed record AppPaths(string DefaultSettingsFile, string UserSettingsFile, string LogFile)
{
    /// <summary>
    /// The environment variable that replaces the data folder. This allows test runs without
    /// touching the user's own settings.
    /// </summary>
    public const string DataDirectoryVariable = "DESKDUCK_DATA_DIR";

    private const string SettingsFileName = "appsettings.json";

    /// <summary>Returns the paths of the installed application.</summary>
    public static AppPaths CreateDefault()
    {
        string? dataDirectory = Environment.GetEnvironmentVariable(DataDirectoryVariable);
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            dataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskDuck");
        }

        return Create(AppContext.BaseDirectory, dataDirectory);
    }

    /// <summary>Returns the paths for the given folders.</summary>
    /// <param name="applicationDirectory">The folder with the shipped settings.</param>
    /// <param name="dataDirectory">The folder for the user's settings and the logs.</param>
    public static AppPaths Create(string applicationDirectory, string dataDirectory)
    {
        // Configuration files need absolute paths.
        string data = Path.GetFullPath(dataDirectory);
        return new AppPaths(
            Path.GetFullPath(Path.Combine(applicationDirectory, SettingsFileName)),
            Path.Combine(data, SettingsFileName),
            Path.Combine(data, "logs", "deskduck.log"));
    }

    /// <summary>Copies the shipped settings on the first start. Existing settings are kept.</summary>
    public void EnsureUserSettingsExist()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(UserSettingsFile)!);

        if (!File.Exists(UserSettingsFile))
            File.Copy(DefaultSettingsFile, UserSettingsFile);
    }
}
