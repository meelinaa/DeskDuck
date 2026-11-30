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
        RamWarningThresholdPercent = 80,
    };

    private readonly Mock<ISystemMetricsProvider> _metrics = new();
    private readonly Mock<INotificationPublisher> _publisher = new();
    private readonly List<NotificationMessage> _published = [];
    private readonly LiveOptions<SystemMonitorOptions> _liveOptions;
    private readonly SystemMonitorService _service;
    private bool _brokerAvailable = true;

    public SystemMonitorServiceTests()
    {
        _publisher
            .Setup(p => p.PublishAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((message, _) => _published.Add(message))
            .ReturnsAsync(() => _brokerAvailable);

        SetMetrics();
        _liveOptions = LiveOptionsFactory.Create(_options);
        _service = new SystemMonitorService(
            _liveOptions,
            _publisher.Object,
            _metrics.Object,
            new FakeTimeProvider(),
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

        Assert.Empty(_published);
    }

    [Theory]
    [InlineData(15.0, 50.0, 50.0, "Akkustand")]
    [InlineData(80.0, 95.0, 50.0, "CPU")]
    [InlineData(80.0, 50.0, 85.0, "RAM")]
    public async Task ValueBeyondItsLimit_CausesOneWarning(double battery, double cpu, double ram, string expected)
    {
        SetMetrics(battery, cpu, ram);

        await CheckAsync();
        await CheckAsync();

        NotificationMessage message = Assert.Single(_published);
        Assert.Equal("SystemMonitor", message.Source);
        Assert.Equal(NotificationSeverity.Warning, message.Severity);
        Assert.Contains(expected, message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SeveralProblems_CauseOneWarningEach()
    {
        SetMetrics(battery: 15, cpu: 95, ram: 85);

        await CheckAsync();

        Assert.Equal(3, _published.Count);
    }

    // Previously the warning counted as sent even when the broker was offline, and was lost.
    [Fact]
    public async Task WarningThatCouldNotBeSent_IsSentAgain()
    {
        SetMetrics(ram: 85);
        _brokerAvailable = false;
        Assert.False(await CheckAsync());

        _brokerAvailable = true;
        Assert.True(await CheckAsync());
        Assert.True(await CheckAsync());

        Assert.Equal(2, _published.Count);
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

        Assert.Equal(2, _published.Count);
    }

    // Previously the app also warned while the charger was connected.
    [Fact]
    public async Task LowBattery_WhileCharging_CausesNoWarning()
    {
        _metrics.Setup(m => m.GetBattery()).Returns(new BatteryReading(5, IsCharging: true));

        await CheckAsync();

        Assert.Empty(_published);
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

        Assert.Equal(2, _published.Count);
    }

    [Fact]
    public async Task UnavailableValues_CauseNoWarning()
    {
        _metrics.Setup(m => m.GetBattery()).Returns((BatteryReading?)null);
        _metrics.Setup(m => m.GetCpuUsageAsync(It.IsAny<CancellationToken>())).ReturnsAsync((double?)null);
        _metrics.Setup(m => m.GetRamUsage()).Returns((double?)null);

        await CheckAsync();

        Assert.Empty(_published);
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

        Assert.Empty(_published);
        _metrics.Verify(m => m.GetBattery(), Times.Never);
        _metrics.Verify(m => m.GetCpuUsageAsync(It.IsAny<CancellationToken>()), Times.Never);
        _metrics.Verify(m => m.GetRamUsage(), Times.Never);
    }

    [Fact]
    public async Task StartedService_ChecksImmediately()
    {
        SetMetrics(ram: 85);

        await _service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => _published.Count == 1, "the first check sent a warning");
        await _service.StopAsync(CancellationToken.None);

        Assert.True(_service.ExecuteTask?.IsCompletedSuccessfully);
    }

    private Task<bool> CheckAsync() => _service.CheckAsync(_options, CancellationToken.None);

    private void SetMetrics(double battery = 80, double cpu = 50, double ram = 50)
    {
        _metrics.Setup(m => m.GetBattery()).Returns(new BatteryReading(battery, IsCharging: false));
        _metrics.Setup(m => m.GetCpuUsageAsync(It.IsAny<CancellationToken>())).ReturnsAsync(cpu);
        _metrics.Setup(m => m.GetRamUsage()).Returns(ram);
    }
}
