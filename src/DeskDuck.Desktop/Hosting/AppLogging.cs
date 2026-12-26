using System.Globalization;
using Serilog;
using Serilog.Events;

namespace DeskDuck.Desktop.Hosting;

/// <summary>Sets up logging before anything else, so startup problems are logged as well.</summary>
internal static class AppLogging
{
    private const int DaysToKeep = 14;

    /// <summary>Starts logging and records errors that nobody else handles.</summary>
    /// <param name="logFile">The log file. A new one is started every day.</param>
    public static void Start(string logFile)
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("System.Net.Http", LogEventLevel.Warning)
            .MinimumLevel.Override("Polly", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
            .WriteTo.File(
                logFile,
                formatProvider: CultureInfo.InvariantCulture,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: DaysToKeep)
            .CreateLogger();

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception: {ExceptionObject}", e.ExceptionObject);
            Log.CloseAndFlush();
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
            Log.Error(e.Exception, "A background task failed unnoticed");
    }
}
