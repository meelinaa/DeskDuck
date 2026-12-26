using DeskDuck.Core.Localization;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Platform;
using Microsoft.Extensions.Options;

namespace DeskDuck.Desktop.Hosting;

/// <summary>Explains why the application could not be started or had to end.</summary>
internal static class ErrorDialog
{
    /// <summary>Shows the problem and where to find more information.</summary>
    /// <param name="summary">What happened, in one sentence.</param>
    /// <param name="exception">The problem.</param>
    /// <param name="paths">The files used by the application.</param>
    public static void Show(string summary, Exception exception, AppPaths paths)
    {
        string reason = exception switch
        {
            OptionsValidationException invalid =>
                Strings.InvalidSettings(string.Join('\n', invalid.Failures)),
            AggregateException several =>
                string.Join('\n', several.InnerExceptions.Select(inner => inner.Message)),
            _ => exception.Message,
        };

        string files = Strings.ErrorFiles(paths.UserSettingsFile, Path.GetDirectoryName(paths.LogFile)!);
        NativeMethods.ShowError("DeskDuck", $"{summary}\n\n{reason}\n\n{files}");
    }
}
