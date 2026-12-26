namespace DeskDuck.Core.Features.Settings;

/// <summary>General settings of the overlay. Bound to the "General" section.</summary>
public sealed record GeneralOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "General";

    /// <summary>The language, or an empty text for the language of Windows.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>The selected character.</summary>
    public string Character { get; set; } = Characters.Character.DefaultId;

    /// <summary>Whether the screen position is shown below the character.</summary>
    public bool ShowCoordinates { get; set; } = true;
}
