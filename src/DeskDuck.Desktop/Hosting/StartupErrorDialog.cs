using DeskDuck.Desktop.Platform;
using DeskDuck.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace DeskDuck.Desktop.Hosting;

/// <summary>Explains why the application could not be started.</summary>
internal static class StartupErrorDialog
{
    /// <summary>Shows the problem and where to find more information.</summary>
    /// <param name="exception">The problem.</param>
    /// <param name="paths">The files used by the application.</param>
    public static void Show(Exception exception, AppPaths paths)
    {
        string reason = exception switch
        {
            OptionsValidationException invalid =>
                $"Ungültige Einstellungen:\n\n{string.Join('\n', invalid.Failures)}",
            AggregateException several =>
                string.Join('\n', several.InnerExceptions.Select(inner => inner.Message)),
            _ => exception.Message,
        };

        NativeMethods.ShowError(
            "DeskDuck",
            $"DeskDuck konnte nicht gestartet werden.\n\n{reason}\n\n"
            + $"Einstellungen: {paths.UserSettingsFile}\n"
            + $"Protokolle: {Path.GetDirectoryName(paths.LogFile)}");
    }
}
