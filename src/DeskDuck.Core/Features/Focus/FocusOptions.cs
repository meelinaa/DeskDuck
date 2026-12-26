using System.ComponentModel.DataAnnotations;

namespace DeskDuck.Core.Features.Focus;

/// <summary>Settings of the focus timer. Bound to the "Focus" section.</summary>
public sealed record FocusOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Focus";

    /// <summary>The longest allowed phase.</summary>
    public const int MaxMinutes = 180;

    /// <summary>The length of a focus phase.</summary>
    [Range(1, MaxMinutes)]
    public int FocusMinutes { get; set; } = 25;

    /// <summary>The length of a short break.</summary>
    [Range(1, MaxMinutes)]
    public int BreakMinutes { get; set; } = 5;

    /// <summary>The length of the long break after several focus phases.</summary>
    [Range(1, MaxMinutes)]
    public int LongBreakMinutes { get; set; } = 15;

    /// <summary>After how many focus phases there is a long break.</summary>
    [Range(1, 12)]
    public int RoundsUntilLongBreak { get; set; } = 4;

    /// <summary>Whether notifications are held back during a focus phase.</summary>
    public bool DoNotDisturb { get; set; } = true;

    /// <summary>Whether the remaining time is shown above the character while the timer runs.</summary>
    public bool ShowCountdown { get; set; } = true;
}
