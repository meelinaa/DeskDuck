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
    private readonly ILogger<WeatherService> _logger = logger;

    /// <inheritdoc/>
    protected override bool IsEnabled(WeatherOptions options) => options.Enabled;

    /// <inheritdoc/>
    protected override TimeSpan GetInterval(WeatherOptions options) =>
        TimeSpan.FromMinutes(options.IntervalMinutes);

    /// <inheritdoc/>
    protected override Task RunOnceAsync(WeatherOptions options, CancellationToken cancellationToken) =>
        PublishWeatherAsync(options, cancellationToken);

    /// <summary>Requests and publishes the weather once. Does nothing without an API key.</summary>
    /// <param name="options">The city and the API key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    internal async Task PublishWeatherAsync(WeatherOptions options, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            LogMissingApiKey();
            return;
        }

        string city = options.GetCity();
        WeatherReport report = await client.GetCurrentAsync(city, options.ApiKey, cancellationToken);

        NotificationMessage message = new()
        {
            Source = "Wetter",
            Severity = NotificationSeverity.Info,
            Text = $"Aktuelles Wetter in {city}: {report.TemperatureCelsius:F1}°C, {report.Description}.",
        };

        await publisher.PublishAsync(message, cancellationToken);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Weather updates are on, but no API key is configured; the update is skipped")]
    private partial void LogMissingApiKey();
}
