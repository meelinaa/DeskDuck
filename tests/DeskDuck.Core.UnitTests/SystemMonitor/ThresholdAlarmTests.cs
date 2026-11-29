using DeskDuck.Core.Features.SystemMonitor;

namespace DeskDuck.Core.UnitTests.SystemMonitor;

public sealed class ThresholdAlarmTests
{
    [Theory]
    [InlineData(false, 85.1, 85, true)]
    [InlineData(false, 85.0, 85, false)]
    [InlineData(false, 10.0, 85, false)]
    [InlineData(true, 19.9, 20, true)]
    [InlineData(true, 20.0, 20, false)]
    [InlineData(true, 90.0, 20, false)]
    public void IsWarningDue_ChecksTheCorrectSide(bool warnWhenBelow, double value, double threshold, bool expected) =>
        Assert.Equal(expected, new ThresholdAlarm(warnWhenBelow).IsWarningDue(value, threshold));

    [Fact]
    public void UntilConfirmed_TheWarningStaysDue()
    {
        ThresholdAlarm alarm = new(warnWhenBelow: false);

        Assert.True(alarm.IsWarningDue(90, 85));
        Assert.True(alarm.IsWarningDue(90, 85));

        alarm.ConfirmWarned();
        Assert.False(alarm.IsWarningDue(90, 85));
    }

    // Previously a value hovering around its limit caused a new warning again and again.
    [Theory]
    [InlineData(false, 86, 84, 80)]
    [InlineData(true, 84, 86, 90)]
    public void NewWarning_NeedsAClearRecovery(
        bool warnWhenBelow, double breached, double almostRecovered, double recovered)
    {
        ThresholdAlarm alarm = new(warnWhenBelow);
        Assert.True(alarm.IsWarningDue(breached, 85));
        alarm.ConfirmWarned();

        Assert.False(alarm.IsWarningDue(almostRecovered, 85));
        Assert.False(alarm.IsWarningDue(breached, 85));

        Assert.False(alarm.IsWarningDue(recovered, 85));
        Assert.True(alarm.IsWarningDue(breached, 85));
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
        Assert.True(alarm.IsWarningDue(breached, threshold));
        alarm.ConfirmWarned();

        Assert.False(alarm.IsWarningDue(recovered, threshold));

        Assert.True(alarm.IsWarningDue(breached, threshold));
    }

    [Fact]
    public void Reset_MakesTheNextWarningDue()
    {
        ThresholdAlarm alarm = new(warnWhenBelow: false);
        alarm.ConfirmWarned();

        alarm.Reset();

        Assert.True(alarm.IsWarningDue(90, 85));
    }
}
