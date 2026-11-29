namespace DeskDuck.Core.Features.Weather;

/// <summary>The current weather.</summary>
/// <param name="TemperatureCelsius">The temperature in degrees Celsius.</param>
/// <param name="Description">A short description, for example "Leichter Regen".</param>
public sealed record WeatherReport(double TemperatureCelsius, string Description);
