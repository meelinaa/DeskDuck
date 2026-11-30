namespace DeskDuck.Core.Features.DoNotDisturb;

/// <summary>When notifications are held back automatically. Bound to the "DoNotDisturb" section.</summary>
public sealed record DoNotDisturbOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "DoNotDisturb";

    /// <summary>Whether it turns on during presentations, games and other full-screen applications.</summary>
    public bool DuringFullScreen { get; set; } = true;

    /// <summary>Whether there is a daily quiet time.</summary>
    public bool ScheduleEnabled { get; set; }

    /// <summary>When the quiet time starts.</summary>
    public TimeOnly ScheduleStart { get; set; } = new(22, 0);

    /// <summary>When the quiet time ends. It can be on the next day.</summary>
    public TimeOnly ScheduleEnd { get; set; } = new(7, 0);

    /// <summary>Returns whether a time is within the quiet time.</summary>
    /// <param name="time">The local time.</param>
    public bool IsQuietTime(TimeOnly time) => ScheduleEnabled && time.IsBetween(ScheduleStart, ScheduleEnd);
}
