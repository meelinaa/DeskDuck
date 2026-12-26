using System.ComponentModel.DataAnnotations;

namespace DeskDuck.Core.Features.SystemMonitor;

/// <summary>
/// Settings of the system monitor. Bound to the "Publishers:SystemMonitor" section.
/// </summary>
public sealed record SystemMonitorOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Publishers:SystemMonitor";

    /// <summary>The shortest allowed check interval.</summary>
    public const int MinIntervalSeconds = 1;

    /// <summary>The longest allowed check interval.</summary>
    public const int MaxIntervalSeconds = 3600;

    /// <summary>Whether the system monitor is on.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The seconds between two checks.</summary>
    [Range(MinIntervalSeconds, MaxIntervalSeconds)]
    public int CheckIntervalSeconds { get; set; } = 60;

    /// <summary>Whether to warn about a low battery.</summary>
    public bool BatteryWarningEnabled { get; set; } = true;

    /// <summary>Warn when the battery level falls below this value.</summary>
    [Range(0, 100)]
    public int BatteryWarningThresholdPercent { get; set; } = 20;

    /// <summary>Whether to warn about a high processor load.</summary>
    public bool CpuWarningEnabled { get; set; } = true;

    /// <summary>Warn when the processor load rises above this value.</summary>
    [Range(0, 100)]
    public int CpuWarningThresholdPercent { get; set; } = 85;

    /// <summary>
    /// How long the processor load has to stay above its limit, in seconds. Starting a program
    /// also causes a high load, but only for a moment.
    /// </summary>
    [Range(0, MaxIntervalSeconds)]
    public int CpuWarningAfterSeconds { get; set; } = 30;

    /// <summary>Whether to warn about a high memory load.</summary>
    public bool RamWarningEnabled { get; set; } = true;

    /// <summary>Warn when the memory load rises above this value.</summary>
    [Range(0, 100)]
    public int RamWarningThresholdPercent { get; set; } = 85;
}
