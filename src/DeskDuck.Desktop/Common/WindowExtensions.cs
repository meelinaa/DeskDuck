using System.Runtime.InteropServices;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Platform;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace DeskDuck.Desktop.Common;

/// <summary>Window functions that WinUI does not offer.</summary>
internal static class WindowExtensions
{
    private const double DefaultDpi = 96;

    /// <summary>Gets the icon of the app and its windows.</summary>
    public static string IconFile { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");

    /// <summary>Returns the window handle.</summary>
    /// <param name="window">The window.</param>
    public static nint GetHandle(this Window window) => WindowNative.GetWindowHandle(window);

    /// <summary>Returns the display scaling, for example 2 for 200 %.</summary>
    /// <param name="window">The window.</param>
    public static double GetScale(this Window window) =>
        NativeMethods.GetDpiForWindow(window.GetHandle()) / DefaultDpi;

    /// <summary>
    /// Sets the size in effective pixels, the unit used in XAML. AppWindow expects physical
    /// pixels, so without the conversion the content would be cut off on scaled displays.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="width">The width in effective pixels.</param>
    /// <param name="height">The height in effective pixels.</param>
    public static void ResizeEffective(this Window window, int width, int height)
    {
        double scale = window.GetScale();
        SizeInt32 size = new((int)Math.Round(width * scale), (int)Math.Round(height * scale));

        if (window.AppWindow.Size != size)
            window.AppWindow.Resize(size);
    }

    /// <summary>
    /// Sets up a window that stays above the character and follows the light or dark theme. It
    /// starts in the middle of its monitor.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="width">The width in effective pixels.</param>
    /// <param name="height">The height in effective pixels.</param>
    public static void ConfigureAsToolWindow(this Window window, int width, int height)
    {
        window.ResizeEffective(width, height);
        window.MoveToCenter(DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary));
        window.AppWindow.SetIcon(IconFile);
        window.AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;

        if (window.AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.IsAlwaysOnTop = true;
    }

    /// <summary>
    /// Sets up a transparent window without a frame. It stays on top, is not shown in the taskbar
    /// and does not take the keyboard focus away from the active application.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="width">The width in effective pixels.</param>
    /// <param name="height">The height in effective pixels.</param>
    /// <returns><c>false</c> when Windows rejected the style or kept the frame.</returns>
    public static bool ConfigureAsOverlay(this Window window, int width, int height)
    {
        window.SystemBackdrop = new TransparentBackdrop();
        window.AppWindow.SetIcon(IconFile);

        OverlappedPresenter presenter = OverlappedPresenter.CreateForToolWindow();
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(false, false);
        window.AppWindow.SetPresenter(presenter);

        // Without a border, the presenter still keeps a frame for resizing. Making the window not
        // resizable does not help: WinUI then uses a dialog frame, which Windows 11 decorates too.
        FramelessWindow frame = new(window.GetHandle());
        window.Closed += (_, _) => frame.Dispose();

        window.ResizeEffective(width, height);
        return window.ApplyOverlayStyle() && frame.IsActive;
    }

    /// <summary>
    /// Reduces the window to the given areas. Everywhere else, clicks reach the windows behind it.
    /// A transparent background alone is not enough: Windows still sends all clicks to the
    /// topmost window.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="areas">The areas in physical pixels, relative to the window content.</param>
    public static void LimitToAreas(this Window window, IEnumerable<RectInt32> areas)
    {
        nint handle = window.GetHandle();
        NativeMethods.ScreenPoint content = default;
        if (!NativeMethods.GetWindowRect(handle, out NativeMethods.ScreenRectangle frame)
            || !NativeMethods.ClientToScreen(handle, ref content))
        {
            return;
        }

        // Regions are relative to the window frame, which can start outside the content.
        int offsetX = content.X - frame.Left;
        int offsetY = content.Y - frame.Top;

        nint region = NativeMethods.CreateRectRgn(0, 0, 0, 0);
        foreach (RectInt32 area in areas)
        {
            int left = area.X + offsetX;
            int top = area.Y + offsetY;
            nint part = NativeMethods.CreateRectRgn(left, top, left + area.Width, top + area.Height);
            _ = NativeMethods.CombineRgn(region, region, part, NativeMethods.CombineBoth);
            NativeMethods.DeleteObject(part);
        }

        // After a success, the region belongs to Windows and must not be deleted here.
        if (NativeMethods.SetWindowRgn(handle, region, redraw: true) == 0)
            NativeMethods.DeleteObject(region);
    }

    /// <summary>
    /// Moves a window to the middle of a monitor and makes it smaller if it does not fit. The
    /// window keeps its size in effective pixels, also on a monitor with a different scaling.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="display">The monitor.</param>
    public static void MoveToCenter(this Window window, DisplayArea display)
    {
        AppWindow appWindow = window.AppWindow;
        RectInt32 work = display.WorkArea;
        ScreenArea screen = new(work.X, work.Y, work.Width, work.Height);

        // First onto the monitor, because its scaling decides the size in physical pixels.
        double scaleBefore = window.GetScale();
        SizeInt32 sizeBefore = appWindow.Size;
        ScreenArea first = WindowPlacement.Center(screen, sizeBefore.Width, sizeBefore.Height);
        appWindow.Move(new PointInt32(first.X, first.Y));

        // Windows may already have adjusted the size to the new scaling. Otherwise, it is done here.
        double scale = window.GetScale();
        SizeInt32 size = appWindow.Size;
        if (Math.Abs(scale - scaleBefore) > 0.001 && size == sizeBefore)
        {
            size = new SizeInt32(
                (int)Math.Round(size.Width * scale / scaleBefore),
                (int)Math.Round(size.Height * scale / scaleBefore));
        }

        ScreenArea area = WindowPlacement.Center(screen, size.Width, size.Height);
        appWindow.MoveAndResize(new RectInt32(area.X, area.Y, area.Width, area.Height));
    }

    private static bool ApplyOverlayStyle(this Window window)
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
