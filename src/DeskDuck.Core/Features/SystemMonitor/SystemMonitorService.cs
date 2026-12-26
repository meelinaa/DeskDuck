using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Features.SystemMonitor;

/// <summary>
/// Regularly checks battery, processor and memory, and shows a warning when a limit is passed.
/// </summary>
/// <param name="options">The live options.</param>
/// <param name="notifications">Shows the warnings.</param>
/// <param name="metrics">Reads the system state.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed class SystemMonitorService(
    LiveOptions<SystemMonitorOptions> options,
    INotificationCenter notifications,
    ISystemMetricsProvider metrics,
    TimeProvider timeProvider,
    ILogger<SystemMonitorService> logger)
    : PeriodicService<SystemMonitorOptions>(options, timeProvider, logger)
{
    /// <summary>The sender of the warnings.</summary>
    public const string Source = "SystemMonitor";

    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly ThresholdAlarm _batteryAlarm = new(warnWhenBelow: true);
    private readonly ThresholdAlarm _cpuAlarm = new(warnWhenBelow: false);
    private readonly ThresholdAlarm _ramAlarm = new(warnWhenBelow: false);

    /// <inheritdoc/>
    protected override bool IsEnabled(SystemMonitorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Enabled)
        {
            // Turning everything off works like turning off each check: the next problem is a new one.
            _batteryAlarm.Reset();
            _cpuAlarm.Reset();
            _ramAlarm.Reset();
        }

        return options.Enabled;
    }

    /// <inheritdoc/>
    protected override TimeSpan GetInterval(SystemMonitorOptions options) =>
        TimeSpan.FromSeconds(options.CheckIntervalSeconds);

    /// <inheritdoc/>
    protected override Task RunOnceAsync(SystemMonitorOptions options, CancellationToken cancellationToken) =>
        CheckAsync(options, cancellationToken);

    /// <summary>Checks every enabled value once.</summary>
    /// <param name="options">The limits.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    internal async Task CheckAsync(SystemMonitorOptions options, CancellationToken cancellationToken)
    {
        TimeSpan interval = GetInterval(options);

        // An empty battery turns the computer off, so this warning is always shown.
        Check(
            _batteryAlarm,
            options.BatteryWarningEnabled ? GetBatteryPercentWhenDischarging() : null,
            options.BatteryWarningThresholdPercent,
            TimeSpan.Zero,
            interval,
            Strings.BatteryLow,
            isImportant: true);

        Check(
            _cpuAlarm,
            options.CpuWarningEnabled ? await metrics.GetCpuUsageAsync(cancellationToken) : null,
            options.CpuWarningThresholdPercent,
            TimeSpan.FromSeconds(options.CpuWarningAfterSeconds),
            interval,
            Strings.CpuHigh);

        Check(
            _ramAlarm,
            options.RamWarningEnabled ? metrics.GetRamUsage() : null,
            options.RamWarningThresholdPercent,
            TimeSpan.Zero,
            interval,
            Strings.MemoryHigh);
    }

    /// <summary>A low battery needs no warning while it is charging.</summary>
    private double? GetBatteryPercentWhenDischarging() =>
        metrics.GetBattery() is { IsCharging: false } battery ? battery.Percent : null;

    private void Check(
        ThresholdAlarm alarm,
        double? value,
        int threshold,
        TimeSpan duration,
        TimeSpan interval,
        Func<double, int, string> createText,
        bool isImportant = false)
    {
        if (value is not { } measured)
        {
            // Turned off, not available or charging: the next problem is a new one.
            alarm.Reset();
            return;
        }

        if (!alarm.IsWarningDue(measured, threshold, _timeProvider.GetUtcNow(), duration, interval))
            return;

        notifications.Post(
            AppMessages.Create(
                Source,
                Strings.SystemWarning,
                createText(measured, threshold),
                NotificationSeverity.Warning),
            isImportant);
    }
}
