using System.Net;
using System.Text.Json;
using DeskDuck.Core.Features.Weather;

namespace DeskDuck.Infrastructure.Weather;

/// <summary>Requests the current weather from OpenWeatherMap.</summary>
internal sealed class OpenWeatherMapClient(IHttpClientFactory httpClientFactory) : IWeatherClient
{
    /// <summary>The name of the HTTP client, which retries failed requests.</summary>
    internal const string HttpClientName = "OpenWeatherMap";

    /// <summary>The address of the service.</summary>
    internal static readonly Uri BaseAddress = new("https://api.openweathermap.org/");

    private const string UnknownDescription = "Unbekannt";

    /// <inheritdoc/>
    public async Task<WeatherResult> GetCurrentAsync(
        string city,
        string apiKey,
        CancellationToken cancellationToken)
    {
        Uri address = new(
            $"data/2.5/weather?q={Uri.EscapeDataString(city)}&appid={Uri.EscapeDataString(apiKey)}&units=metric&lang=de",
            UriKind.Relative);

        using HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        using HttpResponseMessage response = await client.GetAsync(address, cancellationToken);

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => new ApiKeyRejected(),
            HttpStatusCode.NotFound => new CityNotFound(city),
            _ => await ReadReportAsync(response.EnsureSuccessStatusCode(), cancellationToken),
        };
    }

    private static async Task<WeatherReport> ReadReportAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        WeatherResponse? content = await ReadAsync(response, cancellationToken);

        if (content?.Main?.Temp is not { } temperature)
            throw new InvalidDataException("The weather response does not contain a temperature.");

        string? description = content.Weather is [{ Description: var first }, ..] ? first : null;
        return new WeatherReport(
            temperature,
            string.IsNullOrWhiteSpace(description) ? UnknownDescription : description);
    }

    private static async Task<WeatherResponse?> ReadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync(
                WeatherJsonContext.Default.WeatherResponse, cancellationToken);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The weather response is not valid JSON.", ex);
        }
    }
}
