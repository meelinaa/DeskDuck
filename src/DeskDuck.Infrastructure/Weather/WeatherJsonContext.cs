using System.Text.Json.Serialization;

namespace DeskDuck.Infrastructure.Weather;

/// <summary>Source-generated JSON code for the weather response.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(WeatherResponse))]
internal sealed partial class WeatherJsonContext : JsonSerializerContext;
