using System.ComponentModel.DataAnnotations;

namespace DeskDuck.Core.Features.Weather;

/// <summary>Settings of the weather updates. Bound to the "Publishers:Weather" section.</summary>
public sealed record WeatherOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Publishers:Weather";

    /// <summary>The shortest allowed interval.</summary>
    public const int MinIntervalMinutes = 1;

    /// <summary>The longest allowed interval (one day).</summary>
    public const int MaxIntervalMinutes = 1440;

    /// <summary>Whether weather updates are on.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The minutes between two updates.</summary>
    [Range(MinIntervalMinutes, MaxIntervalMinutes)]
    public int IntervalMinutes { get; set; } = 30;

    /// <summary>The OpenWeatherMap API key. Without a key, no updates are requested.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>The city used when <see cref="OverrideCity"/> is empty.</summary>
    [Required(AllowEmptyStrings = false)]
    public string DefaultCity { get; set; } = "Berlin";

    /// <summary>The city chosen by the user.</summary>
    public string OverrideCity { get; set; } = string.Empty;

    /// <summary>Returns the city to request the weather for.</summary>
    public string GetCity() => string.IsNullOrWhiteSpace(OverrideCity) ? DefaultCity : OverrideCity;

    /// <summary>
    /// Returns the options as text without the API key. The text that records generate by default
    /// contains every property, so the key could end up in a log file.
    /// </summary>
    public override string ToString() =>
        $"{nameof(WeatherOptions)} {{ Enabled = {Enabled}, IntervalMinutes = {IntervalMinutes}, City = {GetCity()} }}";
}
