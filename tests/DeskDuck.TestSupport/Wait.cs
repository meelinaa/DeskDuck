using System.Diagnostics;

namespace DeskDuck.TestSupport;

/// <summary>Waits for background work without fixed pauses.</summary>
public static class Wait
{
    /// <summary>The time limit. Without one, a failing test would block the whole test run.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>Checks the condition repeatedly until it is true and fails after a generous time limit.</summary>
    public static async Task UntilAsync(Func<bool> condition, string description)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > Timeout)
                throw new TimeoutException($"Timed out while waiting until {description}.");

            await Task.Delay(10);
        }
    }
}
