namespace DeskDuck.Infrastructure.Weather;

/// <summary>The used part of the OpenWeatherMap response.</summary>
/// <param name="Main">The measured values.</param>
/// <param name="Weather">The weather conditions; the first one is the most important.</param>
internal sealed record WeatherResponse(WeatherValues? Main, IReadOnlyList<WeatherCondition>? Weather);

/// <summary>The measured values.</summary>
/// <param name="Temp">The temperature in degrees Celsius.</param>
internal sealed record WeatherValues(double? Temp);

/// <summary>A weather condition.</summary>
/// <param name="Description">A short description.</param>
internal sealed record WeatherCondition(string? Description);
