namespace DeskDuck.Core.Features.Weather;

/// <summary>
/// The current weather, or a problem that only the user can fix. Temporary problems such as a
/// missing network are exceptions, and the request is repeated.
/// </summary>
public union WeatherResult(WeatherReport, WeatherSetupProblem);

/// <summary>The current weather.</summary>
/// <param name="TemperatureCelsius">The temperature in degrees Celsius.</param>
/// <param name="Description">A short description, for example "Leichter Regen".</param>
public sealed record WeatherReport(double TemperatureCelsius, string Description);

/// <summary>A wrong setting. Repeating the request would not help.</summary>
public closed record class WeatherSetupProblem;

/// <summary>The service rejected the API key.</summary>
public sealed record ApiKeyRejected : WeatherSetupProblem;

/// <summary>The service does not know the city.</summary>
/// <param name="City">The requested city.</param>
public sealed record CityNotFound(string City) : WeatherSetupProblem;
