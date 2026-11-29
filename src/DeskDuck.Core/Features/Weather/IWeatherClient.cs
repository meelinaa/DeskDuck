namespace DeskDuck.Core.Features.Weather;

/// <summary>Requests weather data from an online service.</summary>
public interface IWeatherClient
{
    /// <summary>Returns the current weather for a city.</summary>
    /// <param name="city">The name of the city.</param>
    /// <param name="apiKey">The API key of the service.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="HttpRequestException">The request failed.</exception>
    /// <exception cref="InvalidDataException">The response does not contain the expected data.</exception>
    Task<WeatherReport> GetCurrentAsync(string city, string apiKey, CancellationToken cancellationToken);
}
