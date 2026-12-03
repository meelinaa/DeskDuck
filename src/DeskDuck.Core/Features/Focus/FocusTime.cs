using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Focus;

/// <summary>Shows the time and the phase of the focus timer the same way in every place.</summary>
internal static class FocusTime
{
    /// <summary>Returns the time as text, for example 24:59 or 1:30:00.</summary>
    /// <param name="time">The time.</param>
    public static string Format(TimeSpan time)
    {
        // Rounded up, so a phase of 25 minutes starts with 25:00 and ends with 0:00.
        TimeSpan seconds = TimeSpan.FromSeconds(Math.Ceiling(time.TotalSeconds));
        return seconds.TotalHours >= 1 ? seconds.ToString("h\\:mm\\:ss", null) : seconds.ToString("m\\:ss", null);
    }

    /// <summary>Returns the name of a phase, for example "Short break".</summary>
    /// <param name="phase">The phase.</param>
    public static string GetName(FocusPhase phase) => phase switch
    {
        FocusPhase.Focus => Strings.FocusPhase,
        FocusPhase.ShortBreak => Strings.ShortBreak,
        FocusPhase.LongBreak => Strings.LongBreak,
        _ => Strings.FocusReady,
    };
}
