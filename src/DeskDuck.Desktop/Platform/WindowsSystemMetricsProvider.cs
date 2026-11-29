using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DeskDuck.Core.Features.SystemMonitor;
using Microsoft.Extensions.Logging;
using Windows.Devices.Power;
using Windows.System.Power;

namespace DeskDuck.Desktop.Platform;

/// <summary>Reads battery, processor and memory values from Windows.</summary>
/// <param name="timeProvider">The clock used for the processor measurement.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class WindowsSystemMetricsProvider(
    TimeProvider timeProvider,
    ILogger<WindowsSystemMetricsProvider> logger) : ISystemMetricsProvider
{
    private static readonly TimeSpan CpuSampleTime = TimeSpan.FromMilliseconds(500);

    private readonly ILogger _logger = logger;

    /// <inheritdoc/>
    public BatteryReading? GetBattery()
    {
        try
        {
            BatteryReport report = Battery.AggregateBattery.GetReport();

            if (report.RemainingCapacityInMilliwattHours is not { } remaining
                || report.FullChargeCapacityInMilliwattHours is not { } full
                || full <= 0)
            {
                return null;
            }

            return new BatteryReading(
                Math.Clamp(100.0 * remaining / full, 0, 100),
                report.Status == BatteryStatus.Charging);
        }
        catch (COMException ex)
        {
            LogBatteryUnavailable(ex);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<double?> GetCpuUsageAsync(CancellationToken cancellationToken)
    {
        CpuTimes? first = ReadCpuTimes();
        await Task.Delay(CpuSampleTime, timeProvider, cancellationToken);
        CpuTimes? second = ReadCpuTimes();

        return first is { } earlier && second is { } later
            ? CpuTimes.GetUsagePercent(earlier, later)
            : null;
    }

    /// <inheritdoc/>
    public double? GetRamUsage()
    {
        NativeMethods.MemoryStatus status = new() { Length = (uint)Unsafe.SizeOf<NativeMethods.MemoryStatus>() };
        if (NativeMethods.GlobalMemoryStatusEx(ref status))
            return status.MemoryLoad;

        int errorCode = Marshal.GetLastPInvokeError();
        LogReadFailed("GlobalMemoryStatusEx", errorCode);
        return null;
    }

    private CpuTimes? ReadCpuTimes()
    {
        if (NativeMethods.GetSystemTimes(
            out NativeMethods.FileTime idle,
            out NativeMethods.FileTime kernel,
            out NativeMethods.FileTime user))
        {
            return new CpuTimes(idle.ToUInt64(), kernel.ToUInt64(), user.ToUInt64());
        }

        int errorCode = Marshal.GetLastPInvokeError();
        LogReadFailed("GetSystemTimes", errorCode);
        return null;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "The battery could not be read")]
    private partial void LogBatteryUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "{Function} failed with error {ErrorCode}")]
    private partial void LogReadFailed(string function, int errorCode);
}
