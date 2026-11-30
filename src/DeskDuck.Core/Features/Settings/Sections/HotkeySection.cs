using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Settings.Sections;

/// <summary>The hotkeys.</summary>
public sealed partial class HotkeySection : SettingsSection
{
    /// <summary>Gets or sets a value indicating whether a hotkey brings the character back.</summary>
    [ObservableProperty]
    public partial bool BringBackEnabled { get; set; }

    /// <summary>Gets or sets the hotkey that brings the character back.</summary>
    [ObservableProperty]
    public partial string BringBack { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether a hotkey opens the menu.</summary>
    [ObservableProperty]
    public partial bool MenuEnabled { get; set; }

    /// <summary>Gets or sets the hotkey that opens the menu.</summary>
    [ObservableProperty]
    public partial string Menu { get; set; } = string.Empty;

    /// <inheritdoc/>
    internal override void Load(UserSettings settings)
    {
        BringBackEnabled = settings.Hotkeys.BringBackEnabled;
        BringBack = settings.Hotkeys.BringBack;
        MenuEnabled = settings.Hotkeys.MenuEnabled;
        Menu = settings.Hotkeys.Menu;
    }

    /// <inheritdoc/>
    internal override UserSettings Apply(UserSettings settings) => settings with
    {
        Hotkeys = new HotkeyOptions
        {
            BringBackEnabled = BringBackEnabled,
            BringBack = Normalize(BringBack),
            MenuEnabled = MenuEnabled,
            Menu = Normalize(Menu),
        },
    };

    /// <inheritdoc/>
    internal override string? GetError()
    {
        if ((BringBackEnabled && !HotkeyGesture.TryParse(BringBack, out _))
            || (MenuEnabled && !HotkeyGesture.TryParse(Menu, out _)))
        {
            return Strings.ErrorHotkey;
        }

        return BringBackEnabled && MenuEnabled && Normalize(BringBack) == Normalize(Menu)
            ? Strings.ErrorSameHotkey
            : null;
    }

    private static string Normalize(string text) =>
        HotkeyGesture.TryParse(text, out HotkeyGesture? gesture) ? gesture.ToString() : text.Trim();
}
