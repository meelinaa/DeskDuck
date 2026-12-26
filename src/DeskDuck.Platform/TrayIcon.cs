using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DeskDuck.Platform;

/// <summary>
/// An icon in the notification area of the taskbar. It can be reached with the mouse, by touch
/// and with the keyboard (Windows key + B). Use it on the thread that created the window.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint IconId = 1;
    private const uint AddIcon = 0;
    private const uint ModifyIcon = 1;
    private const uint DeleteIcon = 2;
    private const uint SetVersion = 4;

    // Reports the position of the icon and also keyboard events.
    private const uint Version4 = 4;

    private const uint HasMessage = 0x01;
    private const uint HasIcon = 0x02;
    private const uint HasToolTip = 0x04;
    private const uint ShowToolTip = 0x80;

    private const uint Selected = 0x0400;
    private const uint SelectedByKey = 0x0401;
    private const uint ContextMenu = 0x007B;

    private readonly nint _window;
    private readonly Action<int, int> _onOpen;
    private readonly uint _taskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
    private readonly nint _icon;
    private string _toolTip;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="TrayIcon"/> class and shows the icon.</summary>
    /// <param name="window">The window that receives the messages.</param>
    /// <param name="iconFile">The icon file.</param>
    /// <param name="toolTip">The text for mouse users and screen readers.</param>
    /// <param name="onOpen">Called with the position of the icon when the user wants to see the menu.</param>
    public TrayIcon(nint window, string iconFile, string toolTip, Action<int, int> onOpen)
    {
        _window = window;
        _toolTip = toolTip;
        _onOpen = onOpen;
        _icon = NativeMethods.LoadSmallIcon(iconFile, window);
        IsVisible = Show();
    }

    /// <summary>
    /// Gets a value indicating whether the icon is visible. Directly after signing in, the taskbar
    /// may not be ready yet. The icon then appears as soon as it is.
    /// </summary>
    public bool IsVisible { get; private set; }

    /// <summary>Changes the text for mouse users and screen readers.</summary>
    /// <param name="toolTip">The new text.</param>
    public void SetToolTip(string toolTip)
    {
        _toolTip = toolTip;
        NativeMethods.TrayIconData data = CreateData(HasToolTip | ShowToolTip);
        NativeMethods.Shell_NotifyIcon(ModifyIcon, ref data);
    }

    /// <summary>Handles messages from the icon and the taskbar.</summary>
    /// <param name="message">The message.</param>
    /// <returns><c>true</c> when the message belongs to the icon.</returns>
    public bool Handle(WindowMessage message)
    {
        // The taskbar was started again, for example after a crash. All icons are gone then.
        if (message.Id == _taskbarCreated && !_disposed)
        {
            IsVisible = Show();
            return false;
        }

        if (message.Id != NativeMethods.TrayMessage)
            return false;

        if (GetLow(message.LParam) is Selected or SelectedByKey or ContextMenu)
        {
            // The coordinates can be negative on a monitor to the left of or above the main one.
            _onOpen((short)GetLow(message.WParam), (short)GetHigh(message.WParam));
        }

        return true;
    }

    /// <summary>Removes the icon. Calling it again does nothing.</summary>
    public void Dispose()
    {
        // The app can close its window twice while it ends. Previously the icon handle was then
        // destroyed twice.
        if (_disposed)
            return;

        _disposed = true;
        NativeMethods.TrayIconData data = CreateData(0);
        NativeMethods.Shell_NotifyIcon(DeleteIcon, ref data);
        NativeMethods.DestroyIcon(_icon);
        IsVisible = false;
    }

    private static uint GetLow(nint value) => (uint)((long)value & 0xFFFF);

    private static uint GetHigh(nint value) => (uint)(((long)value >> 16) & 0xFFFF);

    private bool Show()
    {
        NativeMethods.TrayIconData data = CreateData(HasMessage | HasIcon | HasToolTip | ShowToolTip);
        if (!NativeMethods.Shell_NotifyIcon(AddIcon, ref data))
            return false;

        return NativeMethods.Shell_NotifyIcon(SetVersion, ref data);
    }

    private NativeMethods.TrayIconData CreateData(uint flags)
    {
        NativeMethods.TrayIconData data = new()
        {
            Size = (uint)Unsafe.SizeOf<NativeMethods.TrayIconData>(),
            Window = _window,
            Id = IconId,
            Flags = flags,
            CallbackMessage = NativeMethods.TrayMessage,
            Icon = _icon,
            Version = Version4,
        };

        // The text has a fixed length and has to end with a zero.
        ReadOnlySpan<char> text = _toolTip.AsSpan(0, Math.Min(_toolTip.Length, NativeMethods.ToolTipText.Length - 1));
        MemoryMarshal.Cast<char, ushort>(text).CopyTo(data.ToolTip);
        return data;
    }
}
