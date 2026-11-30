using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Features.Weather;

/// <summary>Regularly publishes the current weather as a notification.</summary>
/// <param name="options">The live options.</param>
/// <param name="client">Requests the weather.</param>
/// <param name="publisher">Publishes the notification.</param>
/// <param name="timeProvider">The clock used for the interval.</param>
/// <param name="logger">The logger.</param>
public sealed partial class WeatherService(
    LiveOptions<WeatherOptions> options,
    IWeatherClient client,
    INotificationPublisher publisher,
    TimeProvider timeProvider,
    ILogger<WeatherService> logger)
    : PeriodicService<WeatherOptions>(options, timeProvider, logger)
{
    private const string Source = "Wetter";

    private readonly ILogger<WeatherService> _logger = logger;

    // The same problem is only reported again after the settings have changed.
    private (WeatherOptions Options, WeatherSetupProblem Problem)? _reported;

    /// <inheritdoc/>
    protected override bool IsEnabled(WeatherOptions options) => options.Enabled;

    /// <inheritdoc/>
    protected override TimeSpan GetInterval(WeatherOptions options) =>
        TimeSpan.FromMinutes(options.IntervalMinutes);

    /// <inheritdoc/>
    protected override Task<bool> RunOnceAsync(WeatherOptions options, CancellationToken cancellationToken) =>
        PublishWeatherAsync(options, cancellationToken);

    /// <summary>Requests and publishes the weather once. Does nothing without an API key.</summary>
    /// <param name="options">The city and the API key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns><c>false</c> when the notification could not be sent.</returns>
    internal async Task<bool> PublishWeatherAsync(WeatherOptions options, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            LogMissingApiKey();
            return true;
        }

        string city = options.GetCity();
        return await client.GetCurrentAsync(city, options.ApiKey, cancellationToken) switch
        {
            WeatherReport report => await PublishReportAsync(city, report, cancellationToken),
            WeatherSetupProblem problem => await PublishProblemAsync(options, problem, cancellationToken),
        };
    }

    private static string Explain(WeatherSetupProblem problem) => problem switch
    {
        ApiKeyRejected =>
            "OpenWeatherMap hat den API-Schlüssel abgelehnt. Bitte prüfe ihn in den Einstellungen. "
            + "Neue Schlüssel sind erst nach einiger Zeit aktiv.",
        CityNotFound(var city) =>
            $"OpenWeatherMap kennt die Stadt „{city}“ nicht. Bitte prüfe sie in den Einstellungen.",
    };

    private Task<bool> PublishReportAsync(
        string city,
        WeatherReport report,
        CancellationToken cancellationToken)
    {
        _reported = null;
        return publisher.PublishAsync(
            new NotificationMessage
            {
                Source = Source,
                Severity = NotificationSeverity.Info,
                Text = $"Aktuelles Wetter in {city}: {report.TemperatureCelsius:F1}°C, {report.Description}.",
            },
            cancellationToken);
    }

    private async Task<bool> PublishProblemAsync(
        WeatherOptions options,
        WeatherSetupProblem problem,
        CancellationToken cancellationToken)
    {
        if (_reported == (options, problem))
            return true;

        LogSetupProblem(problem);
        bool isPublished = await publisher.PublishAsync(
            new NotificationMessage
            {
                Source = Source,
                Severity = NotificationSeverity.Warning,
                Text = Explain(problem),
            },
            cancellationToken);

        if (isPublished)
            _reported = (options, problem);

        return isPublished;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Weather updates are on, but no API key is configured; the update is skipped")]
    private partial void LogMissingApiKey();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The weather settings are wrong: {Problem}")]
    private partial void LogSetupProblem(WeatherSetupProblem problem);
}
