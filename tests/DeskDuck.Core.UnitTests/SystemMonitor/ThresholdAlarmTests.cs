using DeskDuck.Core.Features.SystemMonitor;

namespace DeskDuck.Core.UnitTests.SystemMonitor;

public sealed class ThresholdAlarmTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(false, 85.1, 85, true)]
    [InlineData(false, 85.0, 85, false)]
    [InlineData(false, 10.0, 85, false)]
    [InlineData(true, 19.9, 20, true)]
    [InlineData(true, 20.0, 20, false)]
    [InlineData(true, 90.0, 20, false)]
    public void IsWarningDue_ChecksTheCorrectSide(bool warnWhenBelow, double value, double threshold, bool expected) =>
        Assert.Equal(expected, new ThresholdAlarm(warnWhenBelow).IsWarningDue(value, threshold, Start));

    [Fact]
    public void Warning_IsOnlyDueOnce()
    {
        ThresholdAlarm alarm = new(warnWhenBelow: false);

        Assert.True(alarm.IsWarningDue(90, 85, Start));
        Assert.False(alarm.IsWarningDue(90, 85, Start));
    }

    // Previously a high value before and one after eight hours of sleep caused a warning at once,
    // although the load was never high for 30 seconds in a row.
    [Fact]
    public void GapBetweenTwoChecks_StartsTheDurationAgain()
    {
        ThresholdAlarm alarm = new(warnWhenBelow: false);
        TimeSpan duration = TimeSpan.FromSeconds(30);
        TimeSpan interval = TimeSpan.FromSeconds(10);
        DateTimeOffset awake = Start.AddHours(8);

        Assert.False(alarm.IsWarningDue(99, 85, Start, duration, interval));
        Assert.False(alarm.IsWarningDue(99, 85, Start.AddSeconds(10), duration, interval));
        Assert.False(alarm.IsWarningDue(99, 85, awake, duration, interval));
        Assert.False(alarm.IsWarningDue(99, 85, awake.AddSeconds(10), duration, interval));
        Assert.False(alarm.IsWarningDue(99, 85, awake.AddSeconds(20), duration, interval));
        Assert.True(alarm.IsWarningDue(99, 85, awake.AddSeconds(30), duration, interval));
    }

    // A check can come a little late.
    [Fact]
    public void SmallDelayOfACheck_KeepsTheDuration()
    {
        ThresholdAlarm alarm = new(warnWhenBelow: false);
        TimeSpan duration = TimeSpan.FromSeconds(30);
        TimeSpan interval = TimeSpan.FromSeconds(10);

        Assert.False(alarm.IsWarningDue(99, 85, Start, duration, interval));
        Assert.False(alarm.IsWarningDue(99, 85, Start.AddSeconds(15), duration, interval));
        Assert.True(alarm.IsWarningDue(99, 85, Start.AddSeconds(30), duration, interval));
    }

    // Previously starting a program was enough for a warning about the processor.
    [Fact]
    public void ShortPeaks_AreIgnored()
    {
        ThresholdAlarm alarm = new(warnWhenBelow: false);
        TimeSpan duration = TimeSpan.FromSeconds(30);

        Assert.False(alarm.IsWarningDue(99, 85, Start, duration));
        Assert.False(alarm.IsWarningDue(99, 85, Start.AddSeconds(29), duration));

        // Below the limit for a moment: the time starts again.
        Assert.False(alarm.IsWarningDue(84, 85, Start.AddSeconds(29.5), duration));
        Assert.False(alarm.IsWarningDue(99, 85, Start.AddSeconds(40), duration));
        Assert.False(alarm.IsWarningDue(99, 85, Start.AddSeconds(69), duration));
        Assert.True(alarm.IsWarningDue(99, 85, Start.AddSeconds(70), duration));
    }

    // Previously a value hovering around its limit caused a new warning again and again.
    [Theory]
    [InlineData(false, 86, 84, 80)]
    [InlineData(true, 84, 86, 90)]
    public void NewWarning_NeedsAClearRecovery(
        bool warnWhenBelow, double breached, double almostRecovered, double recovered)
    {
        ThresholdAlarm alarm = new(warnWhenBelow);
        Assert.True(alarm.IsWarningDue(breached, 85, Start));

        Assert.False(alarm.IsWarningDue(almostRecovered, 85, Start));
        Assert.False(alarm.IsWarningDue(breached, 85, Start));

        Assert.False(alarm.IsWarningDue(recovered, 85, Start));
        Assert.True(alarm.IsWarningDue(breached, 85, Start));
    }

    [Theory]
    [InlineData(false, 4, 3, 1.5)]
    [InlineData(false, 1, 0, 0)]
    [InlineData(true, 97, 98, 100)]
    [InlineData(true, 99, 100, 100)]
    public void Recovery_IsPossibleForExtremeLimits(
        bool warnWhenBelow, double breached, double threshold, double recovered)
    {
        ThresholdAlarm alarm = new(warnWhenBelow);
        Assert.True(alarm.IsWarningDue(breached, threshold, Start));

        Assert.False(alarm.IsWarningDue(recovered, threshold, Start));

        Assert.True(alarm.IsWarningDue(breached, threshold, Start));
    }

    [Fact]
    public void Reset_MakesTheNextWarningDue()
    {
        ThresholdAlarm alarm = new(warnWhenBelow: false);
        Assert.True(alarm.IsWarningDue(90, 85, Start));

        alarm.Reset();

        Assert.True(alarm.IsWarningDue(90, 85, Start));
    }
}
