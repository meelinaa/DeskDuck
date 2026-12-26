namespace DeskDuck.Core.Common;

/// <summary>
/// Passes work on to the thread that created this object, usually the user interface thread.
/// Background services raise their events on other threads.
/// </summary>
public sealed class UiThread
{
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;

    /// <summary>Runs the action at once on the right thread, and otherwise queues it there.</summary>
    /// <param name="action">The work to do.</param>
    public void Run(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (_context is null || SynchronizationContext.Current == _context)
            action();
        else
            _context.Post(_ => action(), null);
    }
}
