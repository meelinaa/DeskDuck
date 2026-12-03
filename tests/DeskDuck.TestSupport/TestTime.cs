using System.Globalization;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.TestSupport;

/// <summary>Times in a fixed time zone, so the tests give the same result on every computer.</summary>
public static class TestTime
{
    /// <summary>
    /// The time zone of Berlin. It is UTC+1, and UTC+2 from March 29 to October 25, 2026. Both
    /// changes are at 1:00 UTC.
    /// </summary>
    public static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>The time zone of New York. It is UTC-5 in winter.</summary>
    public static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    /// <summary>Shows a time with its offset, for example "2026-11-30 09:00 +01:00".</summary>
    /// <param name="time">The time.</param>
    public static string Show(DateTimeOffset time) => time.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture);

    /// <summary>Returns a local time in Berlin.</summary>
    /// <param name="text">The time, for example "2026-11-30 09:00".</param>
    public static DateTimeOffset At(string text)
    {
        DateTime local = DateTime.Parse(text, CultureInfo.InvariantCulture);
        return new DateTimeOffset(local, Berlin.GetUtcOffset(local));
    }

    /// <summary>Creates a clock in Berlin.</summary>
    /// <param name="text">The local start time, for example "2026-11-30 09:00".</param>
    public static FakeTimeProvider CreateClock(string text)
    {
        // It needs a start time in UTC.
        FakeTimeProvider clock = new(At(text).ToUniversalTime());
        clock.SetLocalTimeZone(Berlin);
        return clock;
    }
}
