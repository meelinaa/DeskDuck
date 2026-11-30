using System.ComponentModel.DataAnnotations;

namespace DeskDuck.Core.Features.Shell;

/// <summary>
/// The hotkeys that work no matter which application is active. Bound to the "Hotkeys" section.
/// </summary>
public sealed record HotkeyOptions : IValidatableObject
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Hotkeys";

    /// <summary>Whether a hotkey brings the character back to the main monitor.</summary>
    public bool BringBackEnabled { get; set; } = true;

    /// <summary>The hotkey that brings the character back.</summary>
    public string BringBack { get; set; } = "Ctrl+Alt+Shift+D";

    /// <summary>Whether a hotkey opens the menu.</summary>
    public bool MenuEnabled { get; set; } = true;

    /// <summary>The hotkey that opens the menu.</summary>
    public string Menu { get; set; } = "Ctrl+Alt+Shift+M";

    /// <inheritdoc/>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (BringBackEnabled && !HotkeyGesture.TryParse(BringBack, out _))
            yield return CreateError(nameof(BringBack), BringBack);

        if (MenuEnabled && !HotkeyGesture.TryParse(Menu, out _))
            yield return CreateError(nameof(Menu), Menu);
    }

    private static ValidationResult CreateError(string name, string value) => new(
        $"{name} is not a valid hotkey: '{value}'. A valid one is Ctrl+Alt+Shift+D.", [name]);
}
