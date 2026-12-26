using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;

namespace DeskDuck.Core.Features.Settings;

/// <summary>The settings of all built-in publishers, stored in the "Publishers" section.</summary>
public sealed record PublisherSettings
{
    /// <summary>Settings of the system monitor.</summary>
    public SystemMonitorOptions SystemMonitor { get; set; } = new();

    /// <summary>Settings of the weather updates.</summary>
    public WeatherOptions Weather { get; set; } = new();
}
