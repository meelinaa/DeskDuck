using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace DeskDuck.Desktop.Platform;

/// <summary>Window functions that WinUI does not offer.</summary>
internal static class WindowExtensions
{
    private const double DefaultDpi = 96;

    /// <summary>Returns the window handle.</summary>
    /// <param name="window">The window.</param>
    public static nint GetHandle(this Window window) => WindowNative.GetWindowHandle(window);

    /// <summary>
    /// Sets the size in effective pixels, the unit used in XAML. AppWindow expects physical
    /// pixels, so without the conversion the content would be cut off on scaled displays.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="width">The width in effective pixels.</param>
    /// <param name="height">The height in effective pixels.</param>
    public static void ResizeEffective(this Window window, int width, int height)
    {
        double scale = NativeMethods.GetDpiForWindow(window.GetHandle()) / DefaultDpi;
        SizeInt32 size = new((int)Math.Round(width * scale), (int)Math.Round(height * scale));

        if (window.AppWindow.Size != size)
            window.AppWindow.Resize(size);
    }

    /// <summary>Sets up a window that stays above the duck and follows the light or dark theme.</summary>
    /// <param name="window">The window.</param>
    /// <param name="width">The width in effective pixels.</param>
    /// <param name="height">The height in effective pixels.</param>
    public static void ConfigureAsToolWindow(this Window window, int width, int height)
    {
        window.ResizeEffective(width, height);
        window.AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;

        if (window.AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.IsAlwaysOnTop = true;
    }

    /// <summary>
    /// Hides a window from the taskbar and prevents it from taking the keyboard focus away from
    /// the active application.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns><c>false</c> when Windows rejected the change.</returns>
    public static bool ApplyOverlayStyle(this Window window)
    {
        nint handle = window.GetHandle();
        int style = NativeMethods.GetWindowLong(handle, NativeMethods.ExtendedStyleIndex)
            | NativeMethods.LayeredStyle
            | NativeMethods.ToolWindowStyle
            | NativeMethods.NoActivateStyle;

        // The return value is the previous style, and 0 is a valid one. Only the error code is reliable.
        Marshal.SetLastPInvokeError(0);
        return NativeMethods.SetWindowLong(handle, NativeMethods.ExtendedStyleIndex, style) != 0
            || Marshal.GetLastPInvokeError() == 0;
    }
}
