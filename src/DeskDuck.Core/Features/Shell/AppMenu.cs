using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Shell;

/// <summary>An entry of the menu.</summary>
public closed record class MenuEntry;

/// <summary>An entry that does something.</summary>
/// <param name="Text">The text.</param>
/// <param name="Execute">What it does.</param>
/// <param name="IsChecked">Whether it has a check mark.</param>
public sealed record MenuCommand(string Text, Action Execute, bool IsChecked = false) : MenuEntry;

/// <summary>An entry with a submenu.</summary>
/// <param name="Text">The text.</param>
/// <param name="Entries">The entries of the submenu.</param>
public sealed record MenuGroup(string Text, IReadOnlyList<MenuEntry> Entries) : MenuEntry;

/// <summary>A line between two entries.</summary>
public sealed record MenuSeparator : MenuEntry;

/// <summary>
/// The menu of the application. The character, the icon in the notification area and the hotkey
/// all show this menu, so every function can be reached with the mouse, by touch and with the
/// keyboard.
/// </summary>
/// <param name="shell">Opens the windows.</param>
/// <param name="doNotDisturb">The "do not disturb" service.</param>
/// <param name="movement">The movement of the character.</param>
public sealed class AppMenu(IAppShell shell, IDoNotDisturb doNotDisturb, IDuckMovementController movement)
{
    /// <summary>Creates the entries for the current state and language.</summary>
    public IReadOnlyList<MenuEntry> Build() =>
    [
        new MenuCommand(Strings.Chat, () => shell.Open(WindowKind.Chat)),
        new MenuCommand(Strings.Notifications, () => shell.Open(WindowKind.Notifications)),
        new MenuCommand(Strings.Timers, () => shell.Open(WindowKind.Timers)),
        new MenuSeparator(),
        new MenuCommand(Strings.DoNotDisturb, ToggleDoNotDisturb, doNotDisturb.IsActive),
        new MenuGroup(
            Strings.DoNotDisturbFor,
            [
                CreateTimer(Strings.ForMinutes(30), 30),
                CreateTimer(Strings.ForHours(1), 60),
                CreateTimer(Strings.ForHours(2), 120),
                CreateTimer(Strings.ForHours(8), 480),
            ]),
        new MenuSeparator(),
        new MenuCommand(
            Strings.StandStill,
            () => movement.IsStandingStill = !movement.IsStandingStill,
            movement.IsStandingStill),
        new MenuCommand(Strings.BringBack, shell.BringBackCharacter),
        new MenuSeparator(),
        new MenuCommand(Strings.Settings, () => shell.Open(WindowKind.Settings)),
        new MenuCommand(Strings.Exit, shell.Shutdown),
    ];

    private void ToggleDoNotDisturb()
    {
        if (doNotDisturb.IsActive)
            doNotDisturb.TurnOff();
        else
            doNotDisturb.TurnOn();
    }

    private MenuCommand CreateTimer(string text, int minutes) =>
        new(text, () => doNotDisturb.TurnOn(TimeSpan.FromMinutes(minutes)));
}
