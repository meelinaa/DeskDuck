namespace DeskDuck.Core.Features.SystemMonitor;

/// <summary>
/// Processor times since the system started, as reported by Windows.
/// </summary>
/// <param name="Idle">The idle time.</param>
/// <param name="Kernel">The kernel time, which <em>includes</em> the idle time.</param>
/// <param name="User">The user time.</param>
public readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User)
{
    /// <summary>Calculates the processor load between two samples.</summary>
    /// <param name="earlier">The first sample.</param>
    /// <param name="later">The second sample.</param>
    /// <returns>The load from 0 to 100, or <c>null</c> when the samples cannot be compared.</returns>
    public static double? GetUsagePercent(CpuTimes earlier, CpuTimes later)
    {
        if (later.Idle < earlier.Idle || later.Kernel < earlier.Kernel || later.User < earlier.User)
            return null;

        ulong total = (later.Kernel - earlier.Kernel) + (later.User - earlier.User);
        if (total == 0)
            return null;

        // The counters are not updated at exactly the same moment. Without this limit, slightly more
        // idle than total time would make the unsigned subtraction wrap around to a huge load.
        ulong idle = Math.Min(later.Idle - earlier.Idle, total);
        return 100.0 * (total - idle) / total;
    }
}
