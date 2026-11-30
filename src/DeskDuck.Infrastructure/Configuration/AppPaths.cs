using System.Security.Cryptography;
using System.Text;

namespace DeskDuck.Infrastructure.Configuration;

/// <summary>The files used by the application.</summary>
/// <param name="ApplicationDirectory">The folder with the shipped files. The application never changes them.</param>
/// <param name="DataDirectory">The folder with the user's files. They survive updates of the application.</param>
/// <param name="InstanceName">
/// The name of this instance. Only one instance can use a data folder, and other programs use the
/// name to send it requests.
/// </param>
public sealed record AppPaths(string ApplicationDirectory, string DataDirectory, string InstanceName)
{
    /// <summary>
    /// The environment variable that replaces the data folder. This allows test runs without
    /// touching the user's own settings, also while the installed application is running.
    /// </summary>
    public const string DataDirectoryVariable = "DESKDUCK_DATA_DIR";

    private const string AppName = "DeskDuck";
    private const string SettingsFileName = "appsettings.json";

    /// <summary>Gets the shipped settings.</summary>
    public string DefaultSettingsFile => Path.Combine(ApplicationDirectory, SettingsFileName);

    /// <summary>Gets the user's settings. The file only contains values that differ from the defaults.</summary>
    public string UserSettingsFile => Path.Combine(DataDirectory, SettingsFileName);

    /// <summary>Gets the log file. The current date is added to its name.</summary>
    public string LogFile => Path.Combine(DataDirectory, "logs", "deskduck.log");

    /// <summary>Gets the folder with the included characters.</summary>
    public string IncludedCharactersDirectory => Path.Combine(ApplicationDirectory, "Assets", "Characters");

    /// <summary>Gets the folder with the characters of the user.</summary>
    public string CustomCharactersDirectory => Path.Combine(DataDirectory, "Characters");

    /// <summary>Returns the paths of the installed application.</summary>
    public static AppPaths CreateDefault()
    {
        string? dataDirectory = Environment.GetEnvironmentVariable(DataDirectoryVariable);
        return string.IsNullOrWhiteSpace(dataDirectory)
            ? new AppPaths(
                AppContext.BaseDirectory,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName),
                AppName)
            : Create(AppContext.BaseDirectory, dataDirectory);
    }

    /// <summary>Returns the paths for the given folders, with a separate instance name.</summary>
    /// <param name="applicationDirectory">The folder with the shipped files.</param>
    /// <param name="dataDirectory">The folder for the user's files.</param>
    public static AppPaths Create(string applicationDirectory, string dataDirectory)
    {
        // Configuration files need absolute paths.
        string data = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(data.ToUpperInvariant()));
        return new AppPaths(
            Path.GetFullPath(applicationDirectory), data, $"{AppName}-{Convert.ToHexString(hash, 0, 6)}");
    }

    /// <summary>
    /// Creates the folders. The settings folder has to exist before the configuration is built,
    /// because only then changes to the settings file are noticed.
    /// </summary>
    public void CreateDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(CustomCharactersDirectory);
    }
}
