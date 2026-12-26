namespace DeskDuck.Core.Features.SystemMonitor;

/// <summary>Reads the current state of the computer. <c>null</c> means "not available".</summary>
public interface ISystemMetricsProvider
{
    /// <summary>Reads the battery, if the computer has one.</summary>
    BatteryReading? GetBattery();

    /// <summary>Measures the processor load over a short time.</summary>
    /// <param name="cancellationToken">Cancels the measurement.</param>
    /// <returns>The load from 0 to 100.</returns>
    Task<double?> GetCpuUsageAsync(CancellationToken cancellationToken);

    /// <summary>Reads how much of the memory is in use.</summary>
    /// <returns>The load from 0 to 100.</returns>
    double? GetRamUsage();
}
