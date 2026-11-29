namespace DeskDuck.Core.Features.SystemMonitor;

/// <summary>
/// Decides when a measured value deserves a warning. After a warning, the value has to recover
/// clearly before the next one. Otherwise a value that hovers around its limit would trigger a
/// warning at every check.
/// </summary>
/// <param name="warnWhenBelow">
/// <c>true</c> warns about low values (battery), <c>false</c> about high values (processor, memory).
/// </param>
internal sealed class ThresholdAlarm(bool warnWhenBelow)
{
    /// <summary>How far, in percentage points, a value must move past its limit to count as recovered.</summary>
    internal const double RecoveryMargin = 5;

    private bool _warned;

    /// <summary>Checks a new value.</summary>
    /// <param name="value">The measured value.</param>
    /// <param name="threshold">The limit.</param>
    /// <returns><c>true</c> when a warning is due.</returns>
    public bool IsWarningDue(double value, double threshold)
    {
        if (warnWhenBelow ? value < threshold : value > threshold)
            return !_warned;

        if (HasRecovered(value, threshold))
            _warned = false;

        return false;
    }

    /// <summary>
    /// Records that the warning was delivered. Until then it stays due, so a warning that could
    /// not be sent is tried again.
    /// </summary>
    public void ConfirmWarned() => _warned = true;

    /// <summary>Forgets earlier warnings.</summary>
    public void Reset() => _warned = false;

    // The recovery point stays within reach when a limit is close to 0 or 100.
    private bool HasRecovered(double value, double threshold) => warnWhenBelow
        ? value >= Math.Min(threshold + RecoveryMargin, 100)
        : value <= Math.Max(threshold - RecoveryMargin, threshold / 2);
}
