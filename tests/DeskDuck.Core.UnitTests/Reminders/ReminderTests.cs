using DeskDuck.Core.Features.Reminders;
using DeskDuck.TestSupport;

namespace DeskDuck.Core.UnitTests.Reminders;

/// <summary>November 30, 2026 is a Monday.</summary>
public sealed class ReminderTests
{
    [Theory]
    [InlineData(ReminderRepeat.Daily, "2026-11-30 09:00", "2026-12-01 09:00")]
    [InlineData(ReminderRepeat.Weekly, "2026-11-30 09:00", "2026-12-07 09:00")]
    [InlineData(ReminderRepeat.Weekdays, "2026-12-03 09:00", "2026-12-04 09:00")]
    [InlineData(ReminderRepeat.Weekdays, "2026-12-04 09:00", "2026-12-07 09:00")]
    // Daylight saving time starts and ends: the time of day stays the same.
    [InlineData(ReminderRepeat.Daily, "2027-03-27 09:00", "2027-03-28 09:00")]
    [InlineData(ReminderRepeat.Daily, "2027-10-30 09:00", "2027-10-31 09:00")]
    [InlineData(ReminderRepeat.Weekly, "2027-03-24 09:00", "2027-03-31 09:00")]
    public void GetNext_KeepsTheTimeOfDay(ReminderRepeat repeat, string due, string expected)
    {
        Reminder reminder = Create(due, repeat);

        Reminder? next = reminder.GetNext(reminder.DueAt, TestTime.Berlin);

        Assert.Equal(TestTime.At(expected), next?.DueAt);
        Assert.Equal(TestTime.At(expected).Offset, next?.DueAt.Offset);
        Assert.Equal(reminder with { DueAt = TestTime.At(expected) }, next);
    }

    // 2:30 does not exist on March 28, 2027. Previously the reminder stayed at 3:30 from then on.
    [Fact]
    public void GetNext_AfterATimeThatDoesNotExist_ReturnsToTheChosenTime()
    {
        Reminder? reminder = Create("2027-03-27 02:30", ReminderRepeat.Daily);

        reminder = reminder.GetNext(reminder.DueAt, TestTime.Berlin);
        DateTimeOffset duringTheChange = reminder!.DueAt;
        reminder = reminder.GetNext(duringTheChange, TestTime.Berlin);

        Assert.Equal(new DateTimeOffset(2027, 3, 28, 1, 30, 0, TimeSpan.Zero), duringTheChange);
        Assert.Equal(TestTime.At("2027-03-29 02:30"), reminder?.DueAt);
    }

    // "Every day at 9:00" means 9:00 wherever the user is.
    [Fact]
    public void GetNext_InAnotherTimeZone_UsesTheTimeThere()
    {
        TimeZoneInfo newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        Reminder reminder = Create("2026-11-30 09:00", ReminderRepeat.Daily);

        Reminder? next = reminder.GetNext(reminder.DueAt, newYork);

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(-5)), next?.DueAt);
    }

    [Theory]
    [InlineData(ReminderRepeat.Daily, "2026-12-10 08:59", "2026-12-10 09:00")]
    [InlineData(ReminderRepeat.Daily, "2026-12-10 09:00", "2026-12-11 09:00")]
    [InlineData(ReminderRepeat.Weekly, "2026-12-10 12:00", "2026-12-14 09:00")]
    [InlineData(ReminderRepeat.Weekdays, "2026-12-11 12:00", "2026-12-14 09:00")]
    public void GetNext_SkipsTimesThatHaveAlreadyPassed(ReminderRepeat repeat, string now, string expected) =>
        Assert.Equal(
            TestTime.At(expected),
            Create("2026-11-30 09:00", repeat).GetNext(TestTime.At(now), TestTime.Berlin)?.DueAt);

    [Fact]
    public void GetNext_WithoutRepeating_ReturnsNothing()
    {
        Reminder reminder = Create("2026-11-30 09:00", ReminderRepeat.Once);

        Assert.Null(reminder.GetNext(reminder.DueAt, TestTime.Berlin));
    }

    [Theory]
    [InlineData("10:00", ReminderRepeat.Once, "2026-11-30 09:00", "2026-11-30 10:00")]
    [InlineData("09:00", ReminderRepeat.Once, "2026-11-30 09:00", "2026-12-01 09:00")]
    [InlineData("08:00", ReminderRepeat.Weekly, "2026-11-30 09:00", "2026-12-01 08:00")]
    [InlineData("08:00", ReminderRepeat.Weekdays, "2026-12-04 09:00", "2026-12-07 08:00")]
    [InlineData("10:00", ReminderRepeat.Weekdays, "2026-12-05 09:00", "2026-12-07 10:00")]
    [InlineData("08:00", ReminderRepeat.Once, "2027-03-27 09:00", "2027-03-28 08:00")]
    public void GetFirstTime_IsInTheFuture(string time, ReminderRepeat repeat, string now, string expected)
    {
        DateTimeOffset first = Reminder.GetFirstTime(
            TimeOnly.Parse(time, System.Globalization.CultureInfo.InvariantCulture),
            repeat,
            TestTime.At(now),
            TestTime.Berlin);

        Assert.Equal(TestTime.At(expected), first);
        Assert.Equal(TestTime.At(expected).Offset, first.Offset);
    }

    // Previously a daily reminder at 9:00 that was set in Berlin came at 3:00 in New York.
    [Theory]
    [InlineData(ReminderRepeat.Daily)]
    [InlineData(ReminderRepeat.Weekdays)]
    [InlineData(ReminderRepeat.Weekly)]
    public void InAnotherTimeZone_ARepeatingReminderKeepsItsTimeOfDay(ReminderRepeat repeat)
    {
        Reminder reminder = Create("2026-11-30 09:00", repeat).InTimeZone(TestTime.NewYork);

        Assert.Equal("2026-11-30 09:00 -05:00", TestTime.Show(reminder.DueAt));
    }

    [Fact]
    public void InAnotherTimeZone_ASingleReminderKeepsItsMoment()
    {
        Reminder reminder = Create("2026-11-30 09:00", ReminderRepeat.Once);

        Reminder moved = reminder.InTimeZone(TestTime.NewYork);

        Assert.Equal("2026-11-30 03:00 -05:00", TestTime.Show(moved.DueAt));
        Assert.Equal(reminder.DueAt, moved.DueAt);
    }

    // 2:30 does not exist on March 28, 2027. A daily reminder keeps it as its time of day.
    [Theory]
    [InlineData(ReminderRepeat.Once, "2026-11-30 09:00")]
    [InlineData(ReminderRepeat.Daily, "2026-11-30 09:00")]
    [InlineData(ReminderRepeat.Daily, "2027-03-28 02:30")]
    public void InTheSameTimeZone_NothingChanges(ReminderRepeat repeat, string due)
    {
        Reminder reminder = Create(due, repeat);

        Assert.Same(reminder, reminder.InTimeZone(TestTime.Berlin));
    }

    private static Reminder Create(string due, ReminderRepeat repeat) =>
        new(Guid.NewGuid(), "Drink water", TestTime.At(due), repeat);
}
