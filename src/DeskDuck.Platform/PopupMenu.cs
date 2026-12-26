using DeskDuck.Core.Features.Shell;

namespace DeskDuck.Platform;

/// <summary>
/// Shows the menu of the application as a standard Windows menu. It works without any other
/// window and supports mouse, touch, keyboard and screen readers.
/// </summary>
internal static class PopupMenu
{
    private const uint TextItem = 0x0000;
    private const uint CheckedItem = 0x0008;
    private const uint SubmenuItem = 0x0010;
    private const uint SeparatorItem = 0x0800;

    private const uint ReturnCommand = 0x0100;
    private const uint RightButton = 0x0002;
    private const uint BottomAlign = 0x0020;

    /// <summary>Shows the menu and waits until it is closed. Then runs the selected entry.</summary>
    /// <param name="window">The window that owns the menu.</param>
    /// <param name="entries">The entries.</param>
    /// <param name="x">The x position on the screen.</param>
    /// <param name="y">The y position on the screen.</param>
    public static void Show(nint window, IReadOnlyList<MenuEntry> entries, int x, int y)
    {
        List<MenuCommand> commands = [];
        nint menu = Create(entries, commands);

        try
        {
            // Without this, the menu stays open when the user clicks somewhere else.
            NativeMethods.SetForegroundWindow(window);
            int selected = NativeMethods.TrackPopupMenuEx(
                menu, ReturnCommand | RightButton | BottomAlign, x, y, window, 0);

            // Windows needs another message to close the menu completely.
            NativeMethods.PostMessage(window, 0, 0, 0);

            if (selected > 0 && selected <= commands.Count)
                commands[selected - 1].Execute();
        }
        finally
        {
            // Also destroys the submenus.
            NativeMethods.DestroyMenu(menu);
        }
    }

    /// <summary>Creates the Windows menu. Each command gets its position in the list plus one as ID.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="commands">Receives all commands, including those of submenus.</param>
    internal static nint Create(IReadOnlyList<MenuEntry> entries, List<MenuCommand> commands)
    {
        nint menu = NativeMethods.CreatePopupMenu();
        foreach (MenuEntry entry in entries)
        {
            (uint flags, nuint id, string? text) = entry switch
            {
                MenuCommand command => Add(command, commands),
                MenuGroup group => (SubmenuItem, (nuint)Create(group.Entries, commands), group.Text),
                MenuSeparator => (SeparatorItem, (nuint)0, (string?)null),
            };

            // A single "&" would underline the next letter.
            NativeMethods.AppendMenu(menu, flags, id, text?.Replace("&", "&&", StringComparison.Ordinal));
        }

        return menu;
    }

    private static (uint Flags, nuint Id, string? Text) Add(MenuCommand command, List<MenuCommand> commands)
    {
        commands.Add(command);
        return (command.IsChecked ? CheckedItem : TextItem, (nuint)commands.Count, command.Text);
    }
}
