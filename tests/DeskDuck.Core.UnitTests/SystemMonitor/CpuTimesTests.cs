using DeskDuck.Core.Features.SystemMonitor;

namespace DeskDuck.Core.UnitTests.SystemMonitor;

public sealed class CpuTimesTests
{
    // The kernel time includes the idle time.
    [Theory]
    [InlineData(100, 100, 0, 0.0)]
    [InlineData(0, 50, 50, 100.0)]
    [InlineData(75, 80, 20, 25.0)]
    [InlineData(50, 50, 50, 50.0)]
    public void GetUsagePercent_CalculatesTheLoad(ulong idle, ulong kernel, ulong user, double expected)
    {
        CpuTimes earlier = new(1000, 2000, 3000);
        CpuTimes later = new(1000 + idle, 2000 + kernel, 3000 + user);

        Assert.Equal(expected, CpuTimes.GetUsagePercent(earlier, later));
    }

    // Previously the unsigned subtraction wrapped around and reported a gigantic load.
    [Fact]
    public void GetUsagePercent_WithMoreIdleThanTotalTime_IsZero() =>
        Assert.Equal(0, CpuTimes.GetUsagePercent(new CpuTimes(0, 0, 0), new CpuTimes(101, 100, 0)));

    [Fact]
    public void GetUsagePercent_WithoutElapsedTime_IsUnknown()
    {
        CpuTimes sample = new(1, 2, 3);

        Assert.Null(CpuTimes.GetUsagePercent(sample, sample));
    }

    [Fact]
    public void GetUsagePercent_WithSamplesInTheWrongOrder_IsUnknown() =>
        Assert.Null(CpuTimes.GetUsagePercent(new CpuTimes(10, 20, 30), new CpuTimes(5, 10, 15)));
}
