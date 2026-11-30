using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Common;

/// <summary>
/// Base class for background services that repeat a unit of work at a configurable interval.
/// A failing run is logged, repeated soon, and does not end the service. Changed options apply
/// immediately.
/// </summary>
/// <typeparam name="TOptions">The options that control the service.</typeparam>
/// <param name="options">The live options.</param>
/// <param name="timeProvider">The clock used for the interval.</param>
/// <param name="logger">The logger of the derived service.</param>
public abstract partial class PeriodicService<TOptions>(
    LiveOptions<TOptions> options,
    TimeProvider timeProvider,
    ILogger logger) : BackgroundService
    where TOptions : class, IEquatable<TOptions>
{
    private readonly ILogger _logger = logger;
    private bool _isFailing;

    /// <summary>
    /// The longest wait after a failed run. Without it, a short problem could delay the next
    /// run by hours, for example when the network or the broker is not ready right after startup.
    /// </summary>
    internal static TimeSpan MaxRetryDelay => TimeSpan.FromMinutes(1);

    /// <summary>Returns whether the service should do any work with the given options.</summary>
    /// <param name="options">The current options.</param>
    protected abstract bool IsEnabled(TOptions options);

    /// <summary>Returns the pause between two runs.</summary>
    /// <param name="options">The current options.</param>
    protected abstract TimeSpan GetInterval(TOptions options);

    /// <summary>Performs one unit of work.</summary>
    /// <param name="options">The options for this run.</param>
    /// <param name="cancellationToken">Signals that the application is stopping.</param>
    /// <returns><c>false</c> when the run failed and should be repeated soon.</returns>
    protected abstract Task<bool> RunOnceAsync(TOptions options, CancellationToken cancellationToken);

    /// <inheritdoc/>
    protected sealed override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Captured before the work starts: a change during the run ends the wait below at once.
            OptionsSnapshot<TOptions> snapshot = options.Capture();

            TimeSpan wait = GetInterval(snapshot.Value);
            if (IsEnabled(snapshot.Value) && !await TryRunOnceAsync(snapshot.Value, stoppingToken))
                wait = TimeSpan.FromTicks(Math.Min(wait.Ticks, MaxRetryDelay.Ticks));

            await snapshot.WaitForChangeAsync(wait, timeProvider, stoppingToken);
        }
    }

    private async Task<bool> TryRunOnceAsync(TOptions current, CancellationToken stoppingToken)
    {
        try
        {
            bool isDone = await RunOnceAsync(current, stoppingToken);
            _isFailing = false;
            return isDone;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The application is stopping; this is not an error.
            return true;
        }
#pragma warning disable CA1031 // One failed run must not stop the service; the next run may succeed.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Failed runs are repeated often, so only the first error of a series is logged in full.
            if (_isFailing)
                LogStillFailing(GetType().Name, ex.Message);
            else
                LogRunFailed(ex, GetType().Name);

            _isFailing = true;
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Service} run failed; it is repeated soon")]
    private partial void LogRunFailed(Exception exception, string service);

    [LoggerMessage(Level = LogLevel.Debug, Message = "{Service} run still fails: {Reason}")]
    private partial void LogStillFailing(string service, string reason);
}
