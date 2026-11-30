using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Features.SystemMonitor;

/// <summary>
/// Regularly checks battery, processor and memory, and publishes a warning when a limit is passed.
/// </summary>
/// <param name="options">The live options.</param>
/// <param name="publisher">Publishes the warnings.</param>
/// <param name="metrics">Reads the system state.</param>
/// <param name="timeProvider">The clock used for the interval.</param>
/// <param name="logger">The logger.</param>
public sealed class SystemMonitorService(
    LiveOptions<SystemMonitorOptions> options,
    INotificationPublisher publisher,
    ISystemMetricsProvider metrics,
    TimeProvider timeProvider,
    ILogger<SystemMonitorService> logger)
    : PeriodicService<SystemMonitorOptions>(options, timeProvider, logger)
{
    private const string Source = "SystemMonitor";

    private readonly ThresholdAlarm _batteryAlarm = new(warnWhenBelow: true);
    private readonly ThresholdAlarm _cpuAlarm = new(warnWhenBelow: false);
    private readonly ThresholdAlarm _ramAlarm = new(warnWhenBelow: false);

    /// <inheritdoc/>
    protected override bool IsEnabled(SystemMonitorOptions options) => options.Enabled;

    /// <inheritdoc/>
    protected override TimeSpan GetInterval(SystemMonitorOptions options) =>
        TimeSpan.FromSeconds(options.CheckIntervalSeconds);

    /// <inheritdoc/>
    protected override Task<bool> RunOnceAsync(SystemMonitorOptions options, CancellationToken cancellationToken) =>
        CheckAsync(options, cancellationToken);

    /// <summary>Checks every enabled value once.</summary>
    /// <param name="options">The limits.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns><c>false</c> when a warning could not be sent.</returns>
    internal async Task<bool> CheckAsync(SystemMonitorOptions options, CancellationToken cancellationToken)
    {
        bool batteryDone = await CheckValueAsync(
            _batteryAlarm,
            options.BatteryWarningEnabled ? GetBatteryPercentWhenDischarging() : null,
            options.BatteryWarningThresholdPercent,
            "Akkustand ist niedrig",
            cancellationToken);

        bool cpuDone = await CheckValueAsync(
            _cpuAlarm,
            options.CpuWarningEnabled ? await metrics.GetCpuUsageAsync(cancellationToken) : null,
            options.CpuWarningThresholdPercent,
            "Hohe CPU-Auslastung",
            cancellationToken);

        bool ramDone = await CheckValueAsync(
            _ramAlarm,
            options.RamWarningEnabled ? metrics.GetRamUsage() : null,
            options.RamWarningThresholdPercent,
            "Hohe RAM-Auslastung",
            cancellationToken);

        return batteryDone && cpuDone && ramDone;
    }

    /// <summary>A low battery needs no warning while it is charging.</summary>
    private double? GetBatteryPercentWhenDischarging() =>
        metrics.GetBattery() is { IsCharging: false } battery ? battery.Percent : null;

    private async Task<bool> CheckValueAsync(
        ThresholdAlarm alarm,
        double? value,
        int threshold,
        string warning,
        CancellationToken cancellationToken)
    {
        if (value is not { } measured)
        {
            // Turned off, not available or charging: the next problem is a new one.
            alarm.Reset();
            return true;
        }

        if (!alarm.IsWarningDue(measured, threshold))
            return true;

        NotificationMessage message = new()
        {
            Source = Source,
            Severity = NotificationSeverity.Warning,
            Text = $"{warning}: {measured:F1}% (Schwellenwert: {threshold}%)",
        };

        if (!await publisher.PublishAsync(message, cancellationToken))
            return false;

        alarm.ConfirmWarned();
        return true;
    }
}
