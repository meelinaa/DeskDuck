namespace DeskDuck.Core.Common;

/// <summary>Ways to wait for a task.</summary>
public static class TaskWaitExtensions
{
    /// <summary>
    /// Waits until the task completes, the time is over or the wait is canceled, whichever is
    /// first. Returns normally in all three cases, so callers check the token themselves.
    /// </summary>
    /// <param name="task">The task to wait for. It must not fail.</param>
    /// <param name="limit">The longest time to wait.</param>
    /// <param name="timeProvider">The clock to use.</param>
    /// <param name="cancellationToken">Ends the wait early.</param>
    public static async Task WaitAtMostAsync(
        this Task task,
        TimeSpan limit,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await Task.WhenAny(Task.Delay(limit, timeProvider, timer.Token), task).ConfigureAwait(false);
        await timer.CancelAsync().ConfigureAwait(false);
    }
}
