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
    private DateTimeOffset? _beyondSince;
    private DateTimeOffset? _lastCheck;

    /// <summary>Checks a new value. A warning is only due once.</summary>
    /// <param name="value">The measured value.</param>
    /// <param name="threshold">The limit.</param>
    /// <param name="now">The current time.</param>
    /// <param name="duration">
    /// How long the value has to stay beyond its limit. Short peaks are ignored this way.
    /// </param>
    /// <param name="interval">
    /// The usual time between two checks. After a much longer gap, the duration starts again.
    /// </param>
    /// <returns><c>true</c> when a warning is due.</returns>
    public bool IsWarningDue(
        double value,
        double threshold,
        DateTimeOffset now,
        TimeSpan duration = default,
        TimeSpan interval = default)
    {
        // Nobody knows the values in between, for example during sleep mode. Previously a high
        // value before and one after eight hours of sleep caused a warning at once.
        if (interval > TimeSpan.Zero && now - _lastCheck > interval * 2)
            _beyondSince = null;

        _lastCheck = now;

        if (warnWhenBelow ? value >= threshold : value <= threshold)
        {
            _beyondSince = null;
            if (HasRecovered(value, threshold))
                _warned = false;

            return false;
        }

        _beyondSince ??= now;
        if (_warned || now - _beyondSince < duration)
            return false;

        _warned = true;
        return true;
    }

    /// <summary>Forgets earlier warnings.</summary>
    public void Reset()
    {
        _warned = false;
        _beyondSince = null;
        _lastCheck = null;
    }

    // The recovery point stays within reach when a limit is close to 0 or 100.
    private bool HasRecovered(double value, double threshold) => warnWhenBelow
        ? value >= Math.Min(threshold + RecoveryMargin, 100)
        : value <= Math.Max(threshold - RecoveryMargin, threshold / 2);
}
