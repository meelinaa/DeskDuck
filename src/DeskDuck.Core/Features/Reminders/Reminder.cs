using System.Text.Json.Serialization;

namespace DeskDuck.Core.Features.Reminders;

/// <summary>A reminder of the user.</summary>
/// <param name="Id">Identifies the reminder.</param>
/// <param name="Text">What the user wants to be reminded of.</param>
/// <param name="DueAt">When the reminder is due next.</param>
/// <param name="Repeat">Whether it repeats.</param>
public sealed record Reminder(Guid Id, string Text, DateTimeOffset DueAt, ReminderRepeat Repeat)
{
    /// <summary>
    /// Returns the reminder with its next time, or <c>null</c> when it does not repeat. Times that
    /// have already passed are skipped. The time of day stays the same, also after daylight
    /// saving time has started or ended, and in another time zone.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <param name="timeZone">The local time zone.</param>
    public Reminder? GetNext(DateTimeOffset now, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        if (Repeat == ReminderRepeat.Once)
            return null;

        // The time of day as it was chosen. Converting it would change it for good if it does not
        // exist on the day when daylight saving time starts.
        DateTime next = DueAt.DateTime;
        DateTime localNow = TimeZoneInfo.ConvertTime(now, timeZone).DateTime;
        do
        {
            next = next.AddDays(Repeat == ReminderRepeat.Weekly ? 7 : 1);
        }
        while (next <= localNow || (Repeat == ReminderRepeat.Weekdays && IsWeekend(next)));

        return this with { DueAt = new DateTimeOffset(next, timeZone.GetUtcOffset(next)) };
    }

    /// <summary>Returns the next time for a new reminder at a time of day.</summary>
    /// <param name="time">The local time of day.</param>
    /// <param name="repeat">Reminders for weekdays do not start on a weekend.</param>
    /// <param name="now">The current time.</param>
    /// <param name="timeZone">The local time zone.</param>
    public static DateTimeOffset GetFirstTime(
        TimeOnly time,
        ReminderRepeat repeat,
        DateTimeOffset now,
        TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        DateTime localNow = TimeZoneInfo.ConvertTime(now, timeZone).DateTime;
        DateTime first = localNow.Date + time.ToTimeSpan();
        while (first <= localNow || (repeat == ReminderRepeat.Weekdays && IsWeekend(first)))
            first = first.AddDays(1);

        return new DateTimeOffset(first, timeZone.GetUtcOffset(first));
    }

    private static bool IsWeekend(DateTime day) => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}

/// <summary>How often a reminder repeats.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReminderRepeat>))]
public enum ReminderRepeat
{
    /// <summary>It does not repeat.</summary>
    Once,

    /// <summary>It repeats every day.</summary>
    Daily,

    /// <summary>It repeats from Monday to Friday.</summary>
    Weekdays,

    /// <summary>It repeats on the same day every week.</summary>
    Weekly,
}

/// <summary>The stored reminders.</summary>
public sealed class ReminderDocument
{
    /// <summary>Gets the reminders.</summary>
    public IReadOnlyList<Reminder> Reminders { get; init; } = [];
}
