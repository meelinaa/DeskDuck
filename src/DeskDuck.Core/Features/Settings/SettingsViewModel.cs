using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Features.Settings;

/// <summary>View model of the settings window.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private const int MaxPercent = 100;

    private readonly ISettingsRepository _repository;
    private readonly ILogger<SettingsViewModel> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsViewModel"/> class and loads the settings.
    /// </summary>
    /// <param name="repository">Loads and saves the settings.</param>
    /// <param name="logger">The logger.</param>
    public SettingsViewModel(ISettingsRepository repository, ILogger<SettingsViewModel> logger)
    {
        _repository = repository;
        _logger = logger;
        Load();
    }

    /// <summary>Gets or sets a value indicating whether the duck's position is shown.</summary>
    [ObservableProperty]
    public partial bool ShowCoordinatesEnabled { get; set; }

    /// <summary>Gets or sets the walking speed.</summary>
    [ObservableProperty]
    public partial double DuckSpeed { get; set; }

    /// <summary>Gets or sets the shortest wait in seconds.</summary>
    [ObservableProperty]
    public partial double DuckMinWait { get; set; }

    /// <summary>Gets or sets the longest wait in seconds.</summary>
    [ObservableProperty]
    public partial double DuckMaxWait { get; set; }

    /// <summary>Gets or sets a value indicating whether the system monitor is on.</summary>
    [ObservableProperty]
    public partial bool SysMonitorEnabled { get; set; }

    /// <summary>Gets or sets the seconds between two system checks.</summary>
    [ObservableProperty]
    public partial double SysCheckInterval { get; set; }

    /// <summary>Gets or sets a value indicating whether battery warnings are on.</summary>
    [ObservableProperty]
    public partial bool BatteryEnabled { get; set; }

    /// <summary>Gets or sets the battery level, in percent, below which a warning is sent.</summary>
    [ObservableProperty]
    public partial double BatteryThreshold { get; set; }

    /// <summary>Gets or sets a value indicating whether CPU warnings are on.</summary>
    [ObservableProperty]
    public partial bool CpuEnabled { get; set; }

    /// <summary>Gets or sets the CPU load, in percent, above which a warning is sent.</summary>
    [ObservableProperty]
    public partial double CpuThreshold { get; set; }

    /// <summary>Gets or sets a value indicating whether memory warnings are on.</summary>
    [ObservableProperty]
    public partial bool RamEnabled { get; set; }

    /// <summary>Gets or sets the memory load, in percent, above which a warning is sent.</summary>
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
    public partial string WeatherOverrideCity { get; set; } = string.Empty;

    /// <summary>Gets or sets the error to show, or <c>null</c> when everything is fine.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; set; }

    /// <summary>Gets a value indicating whether there is an error to show.</summary>
    public bool HasError => ErrorMessage is not null;

    /// <summary>Loads the stored settings. Problems are reported in <see cref="ErrorMessage"/>.</summary>
    /// <returns><c>true</c> when the settings were loaded.</returns>
    public bool Load()
    {
        try
        {
            Show(_repository.Load());
            ErrorMessage = null;
            return true;
        }
        catch (SettingsException ex)
        {
            LogLoadFailed(ex);
            ErrorMessage = $"Die Einstellungen konnten nicht geladen werden. {ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// Saves the settings. Values that are not shown in the window keep their stored value.
    /// Problems are reported in <see cref="ErrorMessage"/>.
    /// </summary>
    /// <returns><c>true</c> when the settings were saved.</returns>
    public bool Save()
    {
        try
        {
            // Loaded again, so changes made outside this window in the meantime survive. If this
            // fails, nothing is written and the stored settings stay as they are.
            UserSettings updated = ApplyTo(_repository.Load());

            if (updated.Duck.MinWaitSeconds > updated.Duck.MaxWaitSeconds)
            {
                ErrorMessage = "Die kürzeste Wartezeit darf nicht länger sein als die längste.";
                return false;
            }

            _repository.Save(updated);
            ErrorMessage = null;
            return true;
        }
        catch (SettingsException ex)
        {
            LogSaveFailed(ex);
            ErrorMessage = $"Die Einstellungen wurden nicht gespeichert. {ex.Message}";
            return false;
        }
    }

    private void Show(UserSettings settings)
    {
        ShowCoordinatesEnabled = settings.General.ShowCoordinates;

        DuckSpeed = settings.Duck.Speed;
        DuckMinWait = settings.Duck.MinWaitSeconds;
        DuckMaxWait = settings.Duck.MaxWaitSeconds;

        SystemMonitorOptions monitor = settings.Publishers.SystemMonitor;
        SysMonitorEnabled = monitor.Enabled;
        SysCheckInterval = monitor.CheckIntervalSeconds;
        BatteryEnabled = monitor.BatteryWarningEnabled;
        BatteryThreshold = monitor.BatteryWarningThresholdPercent;
        CpuEnabled = monitor.CpuWarningEnabled;
        CpuThreshold = monitor.CpuWarningThresholdPercent;
        RamEnabled = monitor.RamWarningEnabled;
        RamThreshold = monitor.RamWarningThresholdPercent;

        WeatherOptions weather = settings.Publishers.Weather;
        WeatherEnabled = weather.Enabled;
        WeatherInterval = weather.IntervalMinutes;
        WeatherApiKey = weather.ApiKey;
        WeatherOverrideCity = weather.OverrideCity;
    }

    private UserSettings ApplyTo(UserSettings stored)
    {
        DuckOptions duck = stored.Duck;
        SystemMonitorOptions monitor = stored.Publishers.SystemMonitor;
        WeatherOptions weather = stored.Publishers.Weather;

        return stored with
        {
            General = stored.General with { ShowCoordinates = ShowCoordinatesEnabled },
            Duck = duck with
            {
                Speed = double.IsNaN(DuckSpeed)
                    ? duck.Speed
                    : Math.Clamp(DuckSpeed, DuckOptions.MinSpeed, DuckOptions.MaxSpeed),
                MinWaitSeconds = ToWholeNumber(
                    DuckMinWait, 0, DuckOptions.MaxWaitLimitSeconds, duck.MinWaitSeconds),
                MaxWaitSeconds = ToWholeNumber(
                    DuckMaxWait, 0, DuckOptions.MaxWaitLimitSeconds, duck.MaxWaitSeconds),
            },
            Publishers = stored.Publishers with
            {
                SystemMonitor = monitor with
                {
                    Enabled = SysMonitorEnabled,
                    CheckIntervalSeconds = ToWholeNumber(
                        SysCheckInterval,
                        SystemMonitorOptions.MinIntervalSeconds,
                        SystemMonitorOptions.MaxIntervalSeconds,
                        monitor.CheckIntervalSeconds),
                    BatteryWarningEnabled = BatteryEnabled,
                    BatteryWarningThresholdPercent = ToWholeNumber(
                        BatteryThreshold, 0, MaxPercent, monitor.BatteryWarningThresholdPercent),
                    CpuWarningEnabled = CpuEnabled,
                    CpuWarningThresholdPercent = ToWholeNumber(
                        CpuThreshold, 0, MaxPercent, monitor.CpuWarningThresholdPercent),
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
                    OverrideCity = WeatherOverrideCity.Trim(),
                },
            },
        };
    }

    /// <summary>Converts a number box value. An emptied number box reports NaN.</summary>
    private static int ToWholeNumber(double value, int min, int max, int fallback) =>
        double.IsNaN(value) ? fallback : (int)Math.Clamp(Math.Round(value), min, max);

    [LoggerMessage(Level = LogLevel.Error, Message = "The settings could not be loaded")]
    private partial void LogLoadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The settings could not be saved")]
    private partial void LogSaveFailed(Exception exception);
}
