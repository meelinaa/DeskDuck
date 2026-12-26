using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace DeskDuck.Core.UnitTests.SystemMonitor;

public sealed class SystemMonitorServiceTests : IDisposable
{
    private readonly SystemMonitorOptions _options = new()
    {
        BatteryWarningThresholdPercent = 20,
        CpuWarningThresholdPercent = 90,
        CpuWarningAfterSeconds = 0,
        RamWarningThresholdPercent = 80,
    };

    private readonly Mock<ISystemMetricsProvider> _metrics = new();
    private readonly FakeNotificationCenter _notifications = new();
    private readonly FakeTimeProvider _time = new();
    private readonly TestOptionsMonitor<SystemMonitorOptions> _monitor;
    private readonly LiveOptions<SystemMonitorOptions> _liveOptions;
    private readonly SystemMonitorService _service;

    public SystemMonitorServiceTests()
    {
        SetMetrics();
        _monitor = new TestOptionsMonitor<SystemMonitorOptions>(_options);
        _liveOptions = _monitor.ToLiveOptions();
        _service = new SystemMonitorService(
            _liveOptions,
            _notifications,
            _metrics.Object,
            _time,
            new ListLogger<SystemMonitorService>());
    }

    public void Dispose()
    {
        _service.Dispose();
        _liveOptions.Dispose();
    }

    [Fact]
    public async Task NormalValues_CauseNoWarning()
    {
        await CheckAsync();

        Assert.Empty(_notifications.Posted);
    }

    [Theory]
    [InlineData(15.0, 50.0, 50.0, "Akku niedrig")]
    [InlineData(80.0, 95.0, 50.0, "Prozessorlast")]
    [InlineData(80.0, 50.0, 85.0, "Arbeitsspeicher")]
    public async Task ValueBeyondItsLimit_CausesOneWarning(double battery, double cpu, double ram, string expected)
    {
        SetMetrics(battery, cpu, ram);

        await CheckAsync();
        await CheckAsync();

        NotificationMessage message = Assert.Single(_notifications.Posted);
        Assert.Equal("SystemMonitor", message.Source);
        Assert.Equal(NotificationSeverity.Warning, message.Severity);
        Assert.Contains(expected, message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SeveralProblems_CauseOneWarningEach()
    {
        SetMetrics(battery: 15, cpu: 95, ram: 85);

        await CheckAsync();

        Assert.Equal(3, _notifications.Posted.Count);
    }

    // An empty battery turns the computer off, so "do not disturb" must not hide this warning.
    [Fact]
    public async Task OnlyTheBatteryWarning_IsImportant()
    {
        SetMetrics(battery: 15, cpu: 95, ram: 85);

        await CheckAsync();

        NotificationMessage message = Assert.Single(_notifications.Important);
        Assert.Contains("Akku", message.Text, StringComparison.Ordinal);
    }

    // Previously a short peak of the processor was enough for a warning.
    [Fact]
    public async Task HighCpuUsage_HasToLast()
    {
        SystemMonitorOptions options = _options with { CpuWarningAfterSeconds = 30 };
        SetMetrics(cpu: 99);

        await _service.CheckAsync(options, CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(29));
        await _service.CheckAsync(options, CancellationToken.None);
        Assert.Empty(_notifications.Posted);

        _time.Advance(TimeSpan.FromSeconds(1));
        await _service.CheckAsync(options, CancellationToken.None);
        Assert.Single(_notifications.Posted);
    }

    // The computer slept in between. Previously the warning came at once after waking up.
    [Fact]
    public async Task HighCpuUsage_BeforeAndAfterSleepMode_IsNotEnough()
    {
        SystemMonitorOptions options = _options with { CpuWarningAfterSeconds = 30, CheckIntervalSeconds = 10 };
        SetMetrics(cpu: 99);

        await _service.CheckAsync(options, CancellationToken.None);
        _time.Advance(TimeSpan.FromHours(8));
        await _service.CheckAsync(options, CancellationToken.None);
        Assert.Empty(_notifications.Posted);

        for (int check = 0; check < 3; check++)
        {
            _time.Advance(TimeSpan.FromSeconds(10));
            await _service.CheckAsync(options, CancellationToken.None);
        }

        Assert.Single(_notifications.Posted);
    }

    [Fact]
    public async Task TurningTheMonitorOffAndOn_CausesANewWarning()
    {
        SetMetrics(ram: 85);
        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _notifications.Posted.Count == 1, "the first warning was shown");

        // The service needs a moment to notice that it was turned off.
        for (int attempt = 0; attempt < 200 && _notifications.Posted.Count < 2; attempt++)
        {
            _monitor.Reload(_options with { Enabled = false });
            await Task.Delay(20);
            _monitor.Reload(_options with { Enabled = true });
            await Task.Delay(20);
        }

        await _service.StopAsync(CancellationToken.None);
        Assert.True(_notifications.Posted.Count >= 2);
    }

    [Fact]
    public async Task ValueThatRecovers_CanCauseAnotherWarning()
    {
        SetMetrics(cpu: 95);
        await CheckAsync();
        SetMetrics(cpu: 30);
        await CheckAsync();
        SetMetrics(cpu: 95);
        await CheckAsync();

        Assert.Equal(2, _notifications.Posted.Count);
    }

    // Previously the app also warned while the charger was connected.
    [Fact]
    public async Task LowBattery_WhileCharging_CausesNoWarning()
    {
        _metrics.Setup(m => m.GetBattery()).Returns(new BatteryReading(5, IsCharging: true));

        await CheckAsync();

        Assert.Empty(_notifications.Posted);
    }

    [Fact]
    public async Task LowBattery_AfterUnplugging_CausesANewWarning()
    {
        SetMetrics(battery: 15);
        await CheckAsync();
        _metrics.Setup(m => m.GetBattery()).Returns(new BatteryReading(15, IsCharging: true));
        await CheckAsync();
        SetMetrics(battery: 14);
        await CheckAsync();

        Assert.Equal(2, _notifications.Posted.Count);
    }

    [Fact]
    public async Task UnavailableValues_CauseNoWarning()
    {
        _metrics.Setup(m => m.GetBattery()).Returns((BatteryReading?)null);
        _metrics.Setup(m => m.GetCpuUsageAsync(It.IsAny<CancellationToken>())).ReturnsAsync((double?)null);
        _metrics.Setup(m => m.GetRamUsage()).Returns((double?)null);

        await CheckAsync();

        Assert.Empty(_notifications.Posted);
    }

    [Fact]
    public async Task DisabledChecks_AreNotMeasured()
    {
        SetMetrics(battery: 1, cpu: 100, ram: 100);

        await _service.CheckAsync(
            _options with
            {
                BatteryWarningEnabled = false,
                CpuWarningEnabled = false,
                RamWarningEnabled = false,
            },
            CancellationToken.None);

        Assert.Empty(_notifications.Posted);
        _metrics.Verify(m => m.GetBattery(), Times.Never);
        _metrics.Verify(m => m.GetCpuUsageAsync(It.IsAny<CancellationToken>()), Times.Never);
        _metrics.Verify(m => m.GetRamUsage(), Times.Never);
    }

    [Fact]
    public async Task StartedService_ChecksImmediately()
    {
        SetMetrics(ram: 85);

        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _notifications.Posted.Count == 1, "the first check showed a warning");
        await _service.StopAsync(CancellationToken.None);

        Assert.True(_service.ExecuteTask?.IsCompletedSuccessfully);
    }

    private Task CheckAsync() => _service.CheckAsync(_options, CancellationToken.None);

    private void SetMetrics(double battery = 80, double cpu = 50, double ram = 50)
    {
        _metrics.Setup(m => m.GetBattery()).Returns(new BatteryReading(battery, IsCharging: false));
        _metrics.Setup(m => m.GetCpuUsageAsync(It.IsAny<CancellationToken>())).ReturnsAsync(cpu);
        _metrics.Setup(m => m.GetRamUsage()).Returns(ram);
    }
}
