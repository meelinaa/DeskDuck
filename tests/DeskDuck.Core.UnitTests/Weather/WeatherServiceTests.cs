using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Weather;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace DeskDuck.Core.UnitTests.Weather;

public sealed class WeatherServiceTests : IDisposable
{
    private static readonly WeatherOptions Options = new()
    {
        ApiKey = "key",
        DefaultCity = "Berlin",
        OverrideCity = "Hamburg",
    };

    private readonly Mock<IWeatherClient> _client = new();
    private readonly Mock<INotificationPublisher> _publisher = new();
    private readonly ListLogger<WeatherService> _logger = new();
    private readonly LiveOptions<WeatherOptions> _liveOptions = LiveOptionsFactory.Create(Options);
    private readonly WeatherService _service;

    public WeatherServiceTests()
    {
        _client
            .Setup(c => c.GetCurrentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WeatherReport(22.5, "Leichter Regen"));

        _service = new WeatherService(
            _liveOptions, _client.Object, _publisher.Object, new FakeTimeProvider(), _logger);
    }

    public void Dispose()
    {
        _service.Dispose();
        _liveOptions.Dispose();
    }

    [Fact]
    public async Task WithApiKey_PublishesTheWeather()
    {
        await _service.PublishWeatherAsync(Options, CancellationToken.None);

        _publisher.Verify(p => p.PublishAsync(
            It.Is<NotificationMessage>(m =>
                m.Source == "Wetter"
                && m.Severity == NotificationSeverity.Info
                && m.Text == $"Aktuelles Wetter in Hamburg: {22.5:F1}°C, Leichter Regen."),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Hamburg", "Hamburg")]
    [InlineData("", "Berlin")]
    [InlineData("  ", "Berlin")]
    public async Task City_IsTheUsersChoiceOrTheDefault(string overrideCity, string expected)
    {
        await _service.PublishWeatherAsync(
            Options with { OverrideCity = overrideCity }, CancellationToken.None);

        _client.Verify(c => c.GetCurrentAsync(expected, "key", It.IsAny<CancellationToken>()), Times.Once);
    }

    // Previously the default settings caused a failing request and a logged error every 30 minutes.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task WithoutApiKey_SendsNoRequestAndLogsNoError(string apiKey)
    {
        await _service.PublishWeatherAsync(Options with { ApiKey = apiKey }, CancellationToken.None);

        _client.VerifyNoOtherCalls();
        _publisher.VerifyNoOtherCalls();
        Assert.Equal(0, _logger.Count(LogLevel.Error));
    }

    [Fact]
    public async Task WhenTheRequestFails_LogsTheErrorAndKeepsRunning()
    {
        _client
            .Setup(c => c.GetCurrentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("offline"));

        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _logger.Count(LogLevel.Error) == 1, "the error was logged");

        Assert.False(_service.ExecuteTask?.IsCompleted);
        await _service.StopAsync(CancellationToken.None);
        _publisher.VerifyNoOtherCalls();
    }

    [Fact]
    public void Options_AsText_DoNotContainTheApiKey() =>
        Assert.DoesNotContain("secret", (Options with { ApiKey = "secret" }).ToString(), StringComparison.Ordinal);
}
