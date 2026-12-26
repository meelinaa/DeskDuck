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
    private readonly FakeNotificationCenter _notifications = new();
    private readonly ListLogger<WeatherService> _logger = new();
    private readonly LiveOptions<WeatherOptions> _liveOptions = LiveOptionsFactory.Create(Options);
    private readonly WeatherService _service;

    public WeatherServiceTests()
    {
        _client
            .Setup(c => c.GetCurrentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WeatherReport(22.5, "Leichter Regen"));

        _service = new WeatherService(
            _liveOptions, _client.Object, _notifications, new FakeTimeProvider(), _logger);
    }

    public void Dispose()
    {
        _service.Dispose();
        _liveOptions.Dispose();
    }

    [Fact]
    public async Task WithApiKey_ShowsTheWeather()
    {
        await _service.ShowWeatherAsync(Options, CancellationToken.None);

        NotificationMessage message = Assert.Single(_notifications.Posted);
        Assert.Equal("Weather", message.Source);
        Assert.Equal("Wetter", message.Title);
        Assert.Equal(NotificationSeverity.Info, message.Severity);
        Assert.Equal("Hamburg: 22,5 °C, Leichter Regen", message.Text);
        Assert.Empty(_notifications.Important);
    }

    [Theory]
    [InlineData("Hamburg", "Hamburg")]
    [InlineData("", "Berlin")]
    [InlineData("  ", "Berlin")]
    public async Task City_IsTheUsersChoiceOrTheDefault(string overrideCity, string expected)
    {
        await _service.ShowWeatherAsync(
            Options with { OverrideCity = overrideCity }, CancellationToken.None);

        _client.Verify(c => c.GetCurrentAsync(expected, "key", It.IsAny<CancellationToken>()), Times.Once);
    }

    // Previously the default settings caused a failing request and a logged error every 30 minutes.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task WithoutApiKey_SendsNoRequestAndLogsNoError(string apiKey)
    {
        await _service.ShowWeatherAsync(Options with { ApiKey = apiKey }, CancellationToken.None);

        _client.VerifyNoOtherCalls();
        Assert.Empty(_notifications.Posted);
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

        await _service.ShowWeatherAsync(Options, CancellationToken.None);
        await _service.ShowWeatherAsync(Options with { }, CancellationToken.None);
        NotificationMessage message = Assert.Single(_notifications.Posted);
        Assert.Equal(NotificationSeverity.Warning, message.Severity);
        Assert.Contains(expected, message.Text, StringComparison.Ordinal);

        await _service.ShowWeatherAsync(Options with { ApiKey = "other" }, CancellationToken.None);
        Assert.Equal(2, _notifications.Posted.Count);
    }

    [Fact]
    public async Task ProblemThatReturnsAfterASuccess_IsReportedAgain()
    {
        SetResult(new ApiKeyRejected());
        await _service.ShowWeatherAsync(Options, CancellationToken.None);
        SetResult(new WeatherReport(1, "Nebel"));
        await _service.ShowWeatherAsync(Options, CancellationToken.None);
        SetResult(new ApiKeyRejected());
        await _service.ShowWeatherAsync(Options, CancellationToken.None);

        Assert.Equal(2, _notifications.Texts.Count(text => text.Contains("API-Schlüssel", StringComparison.Ordinal)));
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
        Assert.Empty(_notifications.Posted);
    }

    [Fact]
    public void Options_AsText_DoNotContainTheApiKey() =>
        Assert.DoesNotContain("secret", (Options with { ApiKey = "secret" }).ToString(), StringComparison.Ordinal);

    private void SetResult(WeatherResult result) => _client
        .Setup(c => c.GetCurrentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(result);
}
