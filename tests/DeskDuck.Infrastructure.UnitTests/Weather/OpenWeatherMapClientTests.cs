using System.Globalization;
using System.Net;
using DeskDuck.Core.Features.Weather;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.Infrastructure.Weather;

namespace DeskDuck.Infrastructure.UnitTests.Weather;

public sealed class OpenWeatherMapClientTests
{
    [Fact]
    public async Task Response_IsConverted()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(
            """{"main":{"temp":22.5,"humidity":40},"weather":[{"description":"Leichter Regen"},{"description":"Nebel"}]}""");

        Assert.Equal(new WeatherReport(22.5, "Leichter Regen"), (await RequestAsync(handler)).Value);
    }

    [Theory]
    [InlineData("""{"main":{"temp":0}}""")]
    [InlineData("""{"main":{"temp":0},"weather":[]}""")]
    [InlineData("""{"main":{"temp":0},"weather":null}""")]
    [InlineData("""{"main":{"temp":0},"weather":[{}]}""")]
    [InlineData("""{"main":{"temp":0},"weather":[{"description":" "}]}""")]
    public async Task MissingDescription_IsReplaced(string json)
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(json);

        Assert.Equal(new WeatherReport(0, "Unbekannt"), (await RequestAsync(handler)).Value);
    }

    [Theory]
    [InlineData("""{"main":{"humidity":50}}""")]
    [InlineData("""{"main":{"temp":null}}""")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("<html>not json</html>")]
    [InlineData("""{"main":{"temp":"warm"}}""")]
    public async Task InvalidResponse_IsAnError(string body)
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(body);

        await Assert.ThrowsAsync<InvalidDataException>(() => RequestAsync(handler));
    }

    [Fact]
    public async Task RejectedApiKey_IsASetupProblem()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.ReturningJson("{}", HttpStatusCode.Unauthorized);

        Assert.Equal(new ApiKeyRejected(), (await RequestAsync(handler)).Value);
    }

    [Fact]
    public async Task UnknownCity_IsASetupProblem()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.ReturningJson("{}", HttpStatusCode.NotFound);

        Assert.Equal(new CityNotFound("Atlantis"), (await RequestAsync(handler, city: "Atlantis")).Value);
    }

    [Fact]
    public async Task OtherErrorStatus_IsAnErrorWithoutTheApiKey()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.ReturningJson("{}", HttpStatusCode.TooManyRequests);

        HttpRequestException error =
            await Assert.ThrowsAsync<HttpRequestException>(() => RequestAsync(handler, apiKey: "secret"));

        Assert.Equal(HttpStatusCode.TooManyRequests, error.StatusCode);
        Assert.DoesNotContain("secret", error.ToString(), StringComparison.Ordinal);
    }

    // Previously only the city was escaped, so an API key with special characters could change the request.
    [Fact]
    public async Task CityAndApiKey_AreEscaped()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.ReturningJson("""{"main":{"temp":1}}""");

        await RequestAsync(handler, city: "Köln & Bonn", apiKey: "a&units=imperial");

        Uri address = Assert.Single(handler.Addresses);
        Assert.Equal("api.openweathermap.org", address.Host);
        Assert.Equal(Uri.UriSchemeHttps, address.Scheme);
        Assert.Contains("q=K%C3%B6ln%20%26%20Bonn&", address.Query, StringComparison.Ordinal);
        Assert.Contains("appid=a%26units%3Dimperial&units=metric", address.Query, StringComparison.Ordinal);
        Assert.EndsWith("&lang=de", address.Query, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de", "de")]
    [InlineData("en", "en")]
    [InlineData("zh-Hans", "zh_cn")]
    public void Language_UsesTheNameOfTheService(string language, string expected) =>
        Assert.Equal(expected, OpenWeatherMapClient.GetLanguage(CultureInfo.GetCultureInfo(language)));

    private static Task<WeatherResult> RequestAsync(
        HttpMessageHandler handler,
        string city = "Berlin",
        string apiKey = "key") =>
        new OpenWeatherMapClient(new StubHttpClientFactory(handler, OpenWeatherMapClient.BaseAddress))
            .GetCurrentAsync(city, apiKey, CancellationToken.None);
}
