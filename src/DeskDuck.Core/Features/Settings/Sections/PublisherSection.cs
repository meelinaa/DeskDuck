using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;

namespace DeskDuck.Core.Features.Settings.Sections;

/// <summary>System warnings and the weather.</summary>
public sealed partial class PublisherSection : SettingsSection
{
    private const int MaxPercent = 100;

    /// <summary>Gets or sets a value indicating whether the system monitor is on.</summary>
    [ObservableProperty]
    public partial bool MonitorEnabled { get; set; }

    /// <summary>Gets or sets the seconds between two system checks.</summary>
    [ObservableProperty]
    public partial double CheckInterval { get; set; }

    /// <summary>Gets or sets a value indicating whether battery warnings are on.</summary>
    [ObservableProperty]
    public partial bool BatteryEnabled { get; set; }

    /// <summary>Gets or sets the battery level, in percent, below which a warning is shown.</summary>
    [ObservableProperty]
    public partial double BatteryThreshold { get; set; }

    /// <summary>Gets or sets a value indicating whether processor warnings are on.</summary>
    [ObservableProperty]
    public partial bool CpuEnabled { get; set; }

    /// <summary>Gets or sets the processor load, in percent, above which a warning is shown.</summary>
    [ObservableProperty]
    public partial double CpuThreshold { get; set; }

    /// <summary>Gets or sets how many seconds the processor load has to stay above its limit.</summary>
    [ObservableProperty]
    public partial double CpuSeconds { get; set; }

    /// <summary>Gets or sets a value indicating whether memory warnings are on.</summary>
    [ObservableProperty]
    public partial bool RamEnabled { get; set; }

    /// <summary>Gets or sets the memory load, in percent, above which a warning is shown.</summary>
    [ObservableProperty]
    public partial double RamThreshold { get; set; }

    /// <summary>Gets or sets a value indicating whether weather updates are on.</summary>
    [ObservableProperty]
    public partial bool WeatherEnabled { get; set; }

    /// <summary>Gets or sets the minutes between two weather updates.</summary>
    [ObservableProperty]
    public partial double WeatherInterval { get; set; }

    /// <summary>Gets or sets the OpenWeatherMap API key.</summary>
    [ObservableProperty]
    public partial string WeatherApiKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the city for the weather; empty means the default city.</summary>
    [ObservableProperty]
    public partial string WeatherCity { get; set; } = string.Empty;

    /// <inheritdoc/>
    internal override void Load(UserSettings settings)
    {
        SystemMonitorOptions monitor = settings.Publishers.SystemMonitor;
        MonitorEnabled = monitor.Enabled;
        CheckInterval = monitor.CheckIntervalSeconds;
        BatteryEnabled = monitor.BatteryWarningEnabled;
        BatteryThreshold = monitor.BatteryWarningThresholdPercent;
        CpuEnabled = monitor.CpuWarningEnabled;
        CpuThreshold = monitor.CpuWarningThresholdPercent;
        CpuSeconds = monitor.CpuWarningAfterSeconds;
        RamEnabled = monitor.RamWarningEnabled;
        RamThreshold = monitor.RamWarningThresholdPercent;

        WeatherOptions weather = settings.Publishers.Weather;
        WeatherEnabled = weather.Enabled;
        WeatherInterval = weather.IntervalMinutes;
        WeatherApiKey = weather.ApiKey;
        WeatherCity = weather.OverrideCity;
    }

    /// <inheritdoc/>
    internal override UserSettings Apply(UserSettings settings)
    {
        SystemMonitorOptions monitor = settings.Publishers.SystemMonitor;
        WeatherOptions weather = settings.Publishers.Weather;

        return settings with
        {
            Publishers = settings.Publishers with
            {
                SystemMonitor = monitor with
                {
                    Enabled = MonitorEnabled,
                    CheckIntervalSeconds = ToWholeNumber(
                        CheckInterval,
                        SystemMonitorOptions.MinIntervalSeconds,
                        SystemMonitorOptions.MaxIntervalSeconds,
                        monitor.CheckIntervalSeconds),
                    BatteryWarningEnabled = BatteryEnabled,
                    BatteryWarningThresholdPercent = ToWholeNumber(
                        BatteryThreshold, 0, MaxPercent, monitor.BatteryWarningThresholdPercent),
                    CpuWarningEnabled = CpuEnabled,
                    CpuWarningThresholdPercent = ToWholeNumber(
                        CpuThreshold, 0, MaxPercent, monitor.CpuWarningThresholdPercent),
                    CpuWarningAfterSeconds = ToWholeNumber(
                        CpuSeconds, 0, SystemMonitorOptions.MaxIntervalSeconds, monitor.CpuWarningAfterSeconds),
                    RamWarningEnabled = RamEnabled,
                    RamWarningThresholdPercent = ToWholeNumber(
                        RamThreshold, 0, MaxPercent, monitor.RamWarningThresholdPercent),
                },
                Weather = weather with
                {
                    Enabled = WeatherEnabled,
                    IntervalMinutes = ToWholeNumber(
                        WeatherInterval,
                        WeatherOptions.MinIntervalMinutes,
                        WeatherOptions.MaxIntervalMinutes,
                        weather.IntervalMinutes),
                    ApiKey = WeatherApiKey.Trim(),
                    OverrideCity = WeatherCity.Trim(),
                },
            },
        };
    }
}
