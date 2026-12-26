using System.Text.Json.Serialization;
using DeskDuck.Core.Features.Settings;

namespace DeskDuck.Infrastructure.Settings;

/// <summary>Source-generated JSON code for the settings.</summary>
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(UserSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
