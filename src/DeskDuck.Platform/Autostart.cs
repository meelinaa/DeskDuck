using System.Security;
using DeskDuck.Core.Features.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace DeskDuck.Platform;

/// <summary>
/// The automatic start of the app without a package. Windows reads the entries of the current
/// user when the user signs in. No administrator rights are needed.
/// </summary>
internal sealed partial class RegistryAutostart(
    ILogger<RegistryAutostart> logger,
    string? executable = null,
    string keyPath = RegistryAutostart.WindowsKey) : IAutostart
{
    private const string WindowsKey = @"Software\Microsoft\Windows\CurrentVersion";
    private const string ValueName = "DeskDuck";

    private readonly ILogger _logger = logger;
    private readonly string _runKey = $@"{keyPath}\Run";

    // Here, Windows remembers what the user has turned off in the Task Manager or the settings.
    private readonly string _approvalKey = $@"{keyPath}\Explorer\StartupApproved\Run";

    // With quotes, because the path can contain spaces. Without them, Windows could start another
    // program, for example "C:\Program.exe".
    private readonly string _command = $"\"{executable ?? Environment.ProcessPath}\"";

    /// <inheritdoc/>
    public Task<bool> IsEnabledAsync() => Task.FromResult(IsEnabled());

    /// <inheritdoc/>
    public Task<bool> SetEnabledAsync(bool isEnabled)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(_runKey);
            if (isEnabled)
                key.SetValue(ValueName, _command);
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            LogChangeFailed(ex);
        }

        return IsEnabledAsync();
    }

    private bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_runKey);

        // An entry for another folder does not start this app, for example after it was moved.
        return _command.Equals(key?.GetValue(ValueName) as string, StringComparison.OrdinalIgnoreCase)
            && !IsTurnedOffByUser();
    }

    private bool IsTurnedOffByUser()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_approvalKey);

        // The first byte is odd when the user has turned the entry off.
        return key?.GetValue(ValueName) is byte[] and [var state, ..] && (state & 1) == 1;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The automatic start could not be changed")]
    private partial void LogChangeFailed(Exception exception);
}

/// <summary>The automatic start of the installed package. It is declared in Package.appxmanifest.</summary>
internal sealed class PackageAutostart : IAutostart
{
    /// <summary>The name of the task in the manifest.</summary>
    internal const string TaskId = "DeskDuckStartup";

    /// <inheritdoc/>
    public async Task<bool> IsEnabledAsync() => IsEnabled((await StartupTask.GetAsync(TaskId)).State);

    /// <inheritdoc/>
    public async Task<bool> SetEnabledAsync(bool isEnabled)
    {
        StartupTask task = await StartupTask.GetAsync(TaskId);
        if (isEnabled)
            return IsEnabled(await task.RequestEnableAsync());

        task.Disable();
        return IsEnabled(task.State);
    }

    private static bool IsEnabled(StartupTaskState state) =>
        state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
}
