using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Features.Weather;

/// <summary>Regularly shows the current weather as a notification.</summary>
/// <param name="options">The live options.</param>
/// <param name="client">Requests the weather.</param>
/// <param name="notifications">Shows the notification.</param>
/// <param name="timeProvider">The clock used for the interval.</param>
/// <param name="logger">The logger.</param>
public sealed partial class WeatherService(
    LiveOptions<WeatherOptions> options,
    IWeatherClient client,
    INotificationCenter notifications,
    TimeProvider timeProvider,
    ILogger<WeatherService> logger)
    : PeriodicService<WeatherOptions>(options, timeProvider, logger)
{
    /// <summary>The sender of the weather notifications.</summary>
    public const string Source = "Weather";

    private readonly ILogger<WeatherService> _logger = logger;

    // The same problem is only reported again after the settings have changed.
    private (WeatherOptions Options, WeatherSetupProblem Problem)? _reported;

    /// <summary>Explains a problem. A new problem without a text does not compile.</summary>
    /// <param name="problem">The problem.</param>
    public static string Explain(WeatherSetupProblem problem) => problem switch
    {
        ApiKeyRejected => Strings.WeatherKeyRejected,
        CityNotFound(var city) => Strings.WeatherCityNotFound(city),
    };

    /// <inheritdoc/>
    protected override bool IsEnabled(WeatherOptions options) => options.Enabled;

    /// <inheritdoc/>
    protected override TimeSpan GetInterval(WeatherOptions options) =>
        TimeSpan.FromMinutes(options.IntervalMinutes);

    /// <inheritdoc/>
    protected override Task RunOnceAsync(WeatherOptions options, CancellationToken cancellationToken) =>
        ShowWeatherAsync(options, cancellationToken);

    /// <summary>Requests and shows the weather once. Does nothing without an API key.</summary>
    /// <param name="options">The city and the API key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    internal async Task ShowWeatherAsync(WeatherOptions options, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            LogMissingApiKey();
            return;
        }

        string city = options.GetCity();
        switch (await client.GetCurrentAsync(city, options.ApiKey, cancellationToken))
        {
            case WeatherReport report:
                _reported = null;
                Show(
                    Strings.WeatherNow(city, report.TemperatureCelsius, report.Description),
                    NotificationSeverity.Info);
                break;
            case WeatherSetupProblem problem when _reported != (options, problem):
                _reported = (options, problem);
                LogSetupProblem(problem);
                Show(Explain(problem), NotificationSeverity.Warning);
                break;
        }
    }

    private void Show(string text, NotificationSeverity severity) =>
        notifications.Post(AppMessages.Create(Source, Strings.Weather, text, severity));

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Weather updates are on, but no API key is configured; the update is skipped")]
    private partial void LogMissingApiKey();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The weather settings are wrong: {Problem}")]
    private partial void LogSetupProblem(WeatherSetupProblem problem);
}
