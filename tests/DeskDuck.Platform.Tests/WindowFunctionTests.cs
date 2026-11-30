using System.ComponentModel;
using System.Runtime.CompilerServices;
using DeskDuck.Core.Features.Shell;

namespace DeskDuck.Platform.Tests;

/// <summary>Hotkeys, the icon in the notification area, the menu and the messages of a window.</summary>
public sealed class WindowFunctionTests : IDisposable
{
    private const HotkeyModifiers AllModifiers =
        HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win;

    private const uint TestMessage = 0x0401;

    // Nobody uses these keys, because hardly any keyboard has them.
    private static readonly HotkeyGesture F23 = HotkeyGesture.Create(AllModifiers, 0x86)!;
    private static readonly HotkeyGesture F24 = HotkeyGesture.Create(AllModifiers, 0x87)!;

    private readonly TestWindow _window = new();

    public void Dispose() => _window.Dispose();

    [Fact]
    public void Hotkey_RunsItsOwnAction()
    {
        List<string> actions = [];
        using HotkeyRegistry hotkeys = new(_window.Handle);
        hotkeys.Add(F23, () => actions.Add("F23"));
        hotkeys.Add(F24, () => actions.Add("F24"));

        Assert.True(hotkeys.Handle(new WindowMessage(NativeMethods.HotkeyMessage, 1338, 0)));
        Assert.True(hotkeys.Handle(new WindowMessage(NativeMethods.HotkeyMessage, 1337, 0)));
        Assert.Equal(["F24", "F23"], actions);

        Assert.False(hotkeys.Handle(new WindowMessage(NativeMethods.HotkeyMessage, 1, 0)));
        Assert.False(hotkeys.Handle(new WindowMessage(TestMessage, 1337, 0)));
    }

    // The app then tells the user instead of ending.
    [Fact]
    public void HotkeyThatIsAlreadyInUse_IsRefusedUntilItIsReleased()
    {
        using HotkeyRegistry first = new(_window.Handle);
        using HotkeyRegistry second = new(_window.Handle);
        using TestWindow otherWindow = new();
        using HotkeyRegistry other = new(otherWindow.Handle);
        first.Add(F23, () => { });

        Assert.Throws<Win32Exception>(() => other.Add(F23, () => { }));

        first.Clear();
        Assert.False(first.Handle(new WindowMessage(NativeMethods.HotkeyMessage, 1337, 0)));
        second.Add(F23, () => { });
    }

    [Theory]
    [InlineData(0x0400, true)]
    [InlineData(0x0401, true)]
    [InlineData(0x007B, true)]
    [InlineData(0x0200, false)]
    public void TrayIcon_OpensTheMenuAtItsPosition(int notification, bool opensMenu)
    {
        List<(int X, int Y)> opened = [];

        // Without a window, Windows does not show the icon, but its messages can still be checked.
        using TrayIcon icon = new(0, "missing.ico", "DeskDuck", (x, y) => opened.Add((x, y)));
        Assert.False(icon.IsVisible);

        // The second monitor is to the left of and above the main one.
        nint position = (unchecked((ushort)-300) << 16) | unchecked((ushort)-1200);
        nint notificationAndId = (1 << 16) | notification;
        Assert.True(icon.Handle(new WindowMessage(NativeMethods.TrayMessage, position, notificationAndId)));

        Assert.Equal(opensMenu ? [(-1200, -300)] : [], opened);
        Assert.False(icon.Handle(new WindowMessage(TestMessage, position, notificationAndId)));
    }

    // Windows ignores the icon when the size is wrong. Long texts must not be written behind it.
    [Fact]
    public void TrayIcon_HasTheSizeThatWindowsExpects()
    {
        Assert.Equal(Environment.Is64BitProcess ? 976 : 956, Unsafe.SizeOf<NativeMethods.TrayIconData>());

        using TrayIcon icon = new(0, "missing.ico", new string('x', 500), (_, _) => { });
        icon.SetToolTip(new string('y', 500));
        Assert.False(icon.IsVisible);
    }

    [Fact]
    public void Menu_ContainsAllEntriesAndNumbersItsCommands()
    {
        MenuCommand chat = new("Chat & more", () => { });
        MenuCommand half = new("30 min", () => { });
        MenuCommand exit = new("Exit", () => { }, IsChecked: true);
        List<MenuCommand> commands = [];

        nint menu = PopupMenu.Create(
            [chat, new MenuSeparator(), new MenuGroup("For", [half]), exit], commands);
        try
        {
            Assert.Equal(4, NativeMethods.GetMenuItemCount(menu));
            Assert.Equal([chat, half, exit], commands);
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    [Fact]
    public void MessageHook_GetsEveryMessageUntilItIsDisposed()
    {
        List<WindowMessage> messages = [];
        WindowMessageHook hook = new(_window.Handle, message =>
        {
            if (message.Id == TestMessage)
                messages.Add(message);

            return message.Id == TestMessage;
        });
        Assert.True(hook.IsActive);

        _window.Send(TestMessage, 12, 34);
        hook.Dispose();
        hook.Dispose();
        _window.Send(TestMessage, 56, 78);

        Assert.Equal([new WindowMessage(TestMessage, 12, 34)], messages);
        Assert.False(hook.IsActive);
    }

    [Fact]
    public void MessageHook_PassesOtherMessagesOn()
    {
        const uint getTextLength = 0x000E;
        using WindowMessageHook hook = new(_window.Handle, _ => false);

        Assert.Equal("DeskDuck test".Length, _window.Send(getTextLength));
    }
}
