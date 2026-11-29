namespace DeskDuck.Core.Common;

/// <summary>
/// A value taken from <see cref="LiveOptions{TOptions}"/> and the signal that it is outdated.
/// </summary>
/// <typeparam name="TOptions">The options type.</typeparam>
/// <param name="Value">The options at the time of the snapshot.</param>
/// <param name="Changed">Completes as soon as newer options are available.</param>
public readonly record struct OptionsSnapshot<TOptions>(TOptions Value, Task Changed)
    where TOptions : class
{
    /// <summary>
    /// Waits until <paramref name="delay"/> has passed or the options change, whichever is first.
    /// Returns normally on cancellation, so callers check the token in their loop condition.
    /// </summary>
    /// <param name="delay">The longest time to wait.</param>
    /// <param name="timeProvider">The clock to use.</param>
    /// <param name="cancellationToken">Ends the wait early.</param>
    public async Task WaitForChangeAsync(
        TimeSpan delay,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await Task.WhenAny(Task.Delay(delay, timeProvider, timer.Token), Changed).ConfigureAwait(false);
        await timer.CancelAsync().ConfigureAwait(false);
    }
}
