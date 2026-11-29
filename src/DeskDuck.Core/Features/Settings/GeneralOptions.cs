namespace DeskDuck.Core.Features.Settings;

/// <summary>General settings of the overlay. Bound to the "General" section.</summary>
public sealed record GeneralOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "General";

    /// <summary>Whether the duck's screen position is shown below it.</summary>
    public bool ShowCoordinates { get; set; } = true;
}
