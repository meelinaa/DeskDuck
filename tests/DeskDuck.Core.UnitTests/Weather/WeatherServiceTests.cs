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

    public static TheoryData<WeatherSetupProblem, string> Problems() => new()
    {
        { new ApiKeyRejected(), "API-Schlüssel abgelehnt" },
        { new CityNotFound("Hamburg"), "„Hamburg“" },
    };

    // Previously a wrong API key or city was only written to the log, again at every interval.
    [Theory]
    [MemberData(nameof(Problems))]
    public async Task WrongSettings_AreReportedOnceUntilTheyChange(WeatherSetupProblem problem, string expected)
    {
        SetResult(problem);
        SetPublishResult(true);

        await _service.PublishWeatherAsync(Options, CancellationToken.None);
        Assert.True(await _service.PublishWeatherAsync(Options with { }, CancellationToken.None));
        VerifyPublished(NotificationSeverity.Warning, expected, Times.Once());

        await _service.PublishWeatherAsync(Options with { ApiKey = "other" }, CancellationToken.None);
        VerifyPublished(NotificationSeverity.Warning, expected, Times.Exactly(2));
    }

    [Fact]
    public async Task WrongSettings_ThatCouldNotBeReported_AreReportedAgain()
    {
        SetResult(new ApiKeyRejected());
        SetPublishResult(false);
        Assert.False(await _service.PublishWeatherAsync(Options, CancellationToken.None));

        SetPublishResult(true);
        Assert.True(await _service.PublishWeatherAsync(Options, CancellationToken.None));

        VerifyPublished(NotificationSeverity.Warning, "API-Schlüssel", Times.Exactly(2));
    }

    [Fact]
    public async Task ProblemThatReturnsAfterASuccess_IsReportedAgain()
    {
        SetPublishResult(true);
        SetResult(new ApiKeyRejected());
        await _service.PublishWeatherAsync(Options, CancellationToken.None);
        SetResult(new WeatherReport(1, "Nebel"));
        await _service.PublishWeatherAsync(Options, CancellationToken.None);
        SetResult(new ApiKeyRejected());
        await _service.PublishWeatherAsync(Options, CancellationToken.None);

        VerifyPublished(NotificationSeverity.Warning, "API-Schlüssel", Times.Exactly(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Result_TellsWhetherTheWeatherWasSent(bool isPublished)
    {
        SetPublishResult(isPublished);

        Assert.Equal(isPublished, await _service.PublishWeatherAsync(Options, CancellationToken.None));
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

    private void SetResult(WeatherResult result) => _client
        .Setup(c => c.GetCurrentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(result);

    private void SetPublishResult(bool isPublished) => _publisher
        .Setup(p => p.PublishAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(isPublished);

    private void VerifyPublished(NotificationSeverity severity, string text, Times times) => _publisher.Verify(
        p => p.PublishAsync(
            It.Is<NotificationMessage>(m =>
                m.Severity == severity && m.DisplayText.Contains(text, StringComparison.Ordinal)),
            It.IsAny<CancellationToken>()),
        times);
}
