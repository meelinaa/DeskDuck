using DeskDuck.Core.Common;

namespace DeskDuck.Core.UnitTests.Common;

public sealed class UiThreadTests : IDisposable
{
    private readonly SynchronizationContext? _before = SynchronizationContext.Current;
    private readonly QueueContext _context = new();

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(_before);

    [Fact]
    public void OnTheRightThread_TheActionRunsAtOnce()
    {
        SynchronizationContext.SetSynchronizationContext(_context);
        UiThread thread = new();
        int runs = 0;

        thread.Run(() => runs++);

        Assert.Equal(1, runs);
        Assert.Empty(_context.Waiting);
    }

    [Fact]
    public void OnAnotherThread_TheActionIsQueued()
    {
        SynchronizationContext.SetSynchronizationContext(_context);
        UiThread thread = new();
        SynchronizationContext.SetSynchronizationContext(null);
        int runs = 0;

        thread.Run(() => runs++);
        Assert.Equal(0, runs);

        Assert.Single(_context.Waiting)();
        Assert.Equal(1, runs);
    }

    [Fact]
    public void WithoutAUserInterface_TheActionRunsAtOnce()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        int runs = 0;

        new UiThread().Run(() => runs++);

        Assert.Equal(1, runs);
    }

    /// <summary>Collects the work instead of running it.</summary>
    private sealed class QueueContext : SynchronizationContext
    {
        public List<Action> Waiting { get; } = [];

        public override void Post(SendOrPostCallback d, object? state) => Waiting.Add(() => d(state));
    }
}
