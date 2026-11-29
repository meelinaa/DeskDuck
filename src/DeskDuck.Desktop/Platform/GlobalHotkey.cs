using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DeskDuck.Desktop.Platform;

/// <summary>The hotkey Ctrl+Alt+Shift+D. It works no matter which application is active.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int Id = 1337;

    private readonly nint _window;
    private bool _isRegistered;

    /// <summary>Initializes a new instance of the <see cref="GlobalHotkey"/> class.</summary>
    /// <param name="window">The window that receives the hotkey message.</param>
    /// <exception cref="Win32Exception">The hotkey is not available, usually because another application uses it.</exception>
    public GlobalHotkey(nint window)
    {
        _window = window;

        // Windows reports this problem only through the return value, not with an exception.
        _isRegistered = NativeMethods.RegisterHotKey(
            window,
            Id,
            NativeMethods.ControlModifier
                | NativeMethods.AltModifier
                | NativeMethods.ShiftModifier
                | NativeMethods.NoRepeatModifier,
            NativeMethods.KeyD);

        if (!_isRegistered)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    /// <summary>Checks whether a window message means that the hotkey was pressed.</summary>
    /// <param name="message">The message.</param>
    /// <param name="wParam">Its first parameter.</param>
    public static bool IsPressed(uint message, nint wParam) =>
        message == NativeMethods.HotkeyMessage && wParam == Id;

    /// <summary>Releases the hotkey.</summary>
    public void Dispose()
    {
        if (!_isRegistered)
            return;

        _isRegistered = false;
        NativeMethods.UnregisterHotKey(_window, Id);
    }
}
