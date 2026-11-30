using DeskDuck.Core.Common;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Common;

public sealed class PeriodicServiceTests : IAsyncDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly FakeTimeProvider _time = new();
    private readonly ListLogger<PeriodicServiceTests> _logger = new();
    private readonly TestOptionsMonitor<SampleOptions> _monitor = new(new SampleOptions());
    private readonly LiveOptions<SampleOptions> _options;
    private readonly TestService _service;

    public PeriodicServiceTests()
    {
        _options = _monitor.ToLiveOptions();
        _service = new TestService(_options, _time, _logger);
    }

    public async ValueTask DisposeAsync()
    {
        await _service.StopAsync(CancellationToken.None);
        _service.Dispose();
        _options.Dispose();
    }

    [Fact]
    public async Task Start_RunsImmediately()
    {
        await _service.StartAsync(CancellationToken.None);

        await Wait.UntilAsync(() => _service.Runs.Count > 0, "the first run happened");
        Assert.Equal(["first"], _service.Runs);
    }

    [Fact]
    public async Task AfterTheInterval_RunsAgain()
    {
        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _service.Runs.Count == 1, "the first run happened");

        await AdvanceUntilAsync(() => _service.Runs.Count >= 2, "the second run happened");
        Assert.All(_service.Runs, run => Assert.Equal("first", run));
    }

    [Fact]
    public async Task WhenARunFails_LogsTheErrorAndRunsAgain()
    {
        _service.OnRun = _ => _service.Runs.Count == 1
            ? throw new InvalidOperationException("boom")
            : Task.FromResult(true);

        await _service.StartAsync(CancellationToken.None);
        await AdvanceUntilAsync(() => _service.Runs.Count >= 2, "the service ran again");

        LogEntry error = Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Error);
        Assert.Equal("boom", error.Exception?.Message);
        Assert.False(_service.ExecuteTask?.IsCompleted);
    }

    // Without a network, a run fails every minute. That must not fill the log with complete errors.
    [Fact]
    public async Task RepeatedErrors_AreLoggedInFullOnlyOnceUntilARunSucceeds()
    {
        _service.OnRun = _ => _service.Runs.Count is 4
            ? Task.FromResult(true)
            : throw new InvalidOperationException("boom");

        await _service.StartAsync(CancellationToken.None);
        await AdvanceUntilAsync(() => _service.Runs.Count >= 3, "three runs failed");
        Assert.Equal(1, _logger.Count(LogLevel.Error));

        await AdvanceUntilAsync(() => _logger.Count(LogLevel.Error) == 2, "the next series was logged");
        await _service.StopAsync(CancellationToken.None);
        Assert.True(_logger.Count(LogLevel.Debug) >= 2);
    }

    // Previously the weather waited for the whole interval, even if only the network was missing at startup.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task OnlyFailedRuns_AreRepeatedBeforeTheInterval(bool throws, bool succeeds)
    {
        List<DateTimeOffset> times = [];
        _service.OnRun = _ =>
        {
            times.Add(_time.GetUtcNow());
            return throws && !succeeds
                ? throw new InvalidOperationException("boom")
                : Task.FromResult(succeeds);
        };

        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(
            () =>
            {
                if (_service.Runs.Count < 2)
                    _time.Advance(TimeSpan.FromSeconds(10));

                return _service.Runs.Count >= 2;
            },
            "the service ran again");
        await _service.StopAsync(CancellationToken.None);

        TimeSpan pause = times[1] - times[0];
        if (succeeds)
            Assert.True(pause >= Interval, $"The pause was only {pause}.");
        else
            Assert.InRange(pause, PeriodicService<SampleOptions>.MaxRetryDelay, Interval / 2);
    }

    [Fact]
    public async Task WhenDisabled_DoesNotRunUntilItIsEnabled()
    {
        _monitor.Reload(new SampleOptions { Enabled = false });
        await _service.StartAsync(CancellationToken.None);
        await Task.Delay(50);
        Assert.Empty(_service.Runs);

        _monitor.Reload(new SampleOptions { Enabled = true });

        await Wait.UntilAsync(() => _service.Runs.Count == 1, "the enabled service ran");
    }

    [Fact]
    public async Task WhenOptionsChange_RunsImmediatelyWithTheNewOptions()
    {
        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _service.Runs.Count == 1, "the first run happened");

        _monitor.Reload(new SampleOptions { Value = "second" });

        await Wait.UntilAsync(() => _service.Runs.Count == 2, "the change was applied");
        Assert.Equal("second", _service.Runs[^1]);
    }

    // Previously a change during a run was lost and only applied after the full interval.
    [Fact]
    public async Task WhenOptionsChangeDuringARun_TheChangeIsNotLost()
    {
        TaskCompletionSource<bool> finishFirstRun = new();
        _service.OnRun = _ => _service.Runs.Count == 1 ? finishFirstRun.Task : Task.FromResult(true);
        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _service.Runs.Count == 1, "the first run started");

        _monitor.Reload(new SampleOptions { Value = "second" });
        finishFirstRun.SetResult(true);

        await Wait.UntilAsync(() => _service.Runs.Count == 2, "the change was applied without waiting");
        Assert.Equal("second", _service.Runs[^1]);
    }

    [Fact]
    public async Task WhenStoppedDuringARun_EndsWithoutAnError()
    {
        _service.OnRun = async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return true;
        };
        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _service.Runs.Count == 1, "the first run started");

        await _service.StopAsync(CancellationToken.None);

        Assert.True(_service.ExecuteTask?.IsCompletedSuccessfully);
        Assert.Equal(0, _logger.Count(LogLevel.Error));
    }

    private Task AdvanceUntilAsync(Func<bool> condition, string description) => Wait.UntilAsync(
        () =>
        {
            if (condition())
                return true;

            _time.Advance(Interval);
            return condition();
        },
        description);

    private sealed class TestService(LiveOptions<SampleOptions> options, TimeProvider time, ILogger logger)
        : PeriodicService<SampleOptions>(options, time, logger)
    {
        private readonly List<string> _runs = [];

        public Func<CancellationToken, Task<bool>> OnRun { get; set; } = _ => Task.FromResult(true);

        public IReadOnlyList<string> Runs
        {
            get
            {
                lock (_runs)
                {
                    return [.. _runs];
                }
            }
        }

        protected override bool IsEnabled(SampleOptions options) => options.Enabled;

        protected override TimeSpan GetInterval(SampleOptions options) => Interval;

        protected override Task<bool> RunOnceAsync(SampleOptions options, CancellationToken cancellationToken)
        {
            lock (_runs)
            {
                _runs.Add(options.Value);
            }

            return OnRun(cancellationToken);
        }
    }
}
