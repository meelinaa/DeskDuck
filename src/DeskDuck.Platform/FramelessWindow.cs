namespace DeskDuck.Platform;

/// <summary>
/// Removes everything that Windows draws around a window: the frame, the border, the rounded
/// corners and the shadow. The content then fills the whole window.
/// </summary>
/// <remarks>
/// A WinUI window without border and title bar still has an invisible frame for resizing. Windows
/// 11 can draw a border, rounded corners and a light line at the top around it. The region of an
/// overlay usually hides them, but not always: while Visual Studio debugged the app, they
/// appeared around the speech bubble.
/// </remarks>
internal sealed class FramelessWindow : IDisposable
{
    // DWMWA_NCRENDERING_POLICY with DWMNCRP_DISABLED: no frame, border or shadow.
    private const uint RenderingPolicyAttribute = 2;
    private const int RenderingDisabled = 1;

    // DWMWA_WINDOW_CORNER_PREFERENCE with DWMWCP_DONOTROUND.
    private const uint CornerAttribute = 33;
    private const int SquareCorners = 1;

    // DWMWA_BORDER_COLOR with DWMWA_COLOR_NONE.
    private const uint BorderColorAttribute = 34;
    private const int NoColor = unchecked((int)0xFFFFFFFE);

    // SWP_FRAMECHANGED, without moving, resizing, activating or changing the order.
    private const uint FrameChanged = 0x0020 | 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0200;

    private readonly WindowMessageHook _hook;

    /// <summary>Initializes a new instance of the <see cref="FramelessWindow"/> class.</summary>
    /// <param name="window">The window handle.</param>
    public FramelessWindow(nint window)
    {
        _hook = new WindowMessageHook(window, OnMessage);

        // The last two only exist since Windows 11. Older versions do not draw them anyway.
        _ = NativeMethods.DwmSetWindowAttribute(window, RenderingPolicyAttribute, RenderingDisabled, sizeof(int));
        _ = NativeMethods.DwmSetWindowAttribute(window, CornerAttribute, SquareCorners, sizeof(int));
        _ = NativeMethods.DwmSetWindowAttribute(window, BorderColorAttribute, NoColor, sizeof(int));

        // Windows only asks for the size of the frame again after this.
        _ = NativeMethods.SetWindowPos(window, 0, 0, 0, 0, 0, FrameChanged);
    }

    /// <summary>Gets a value indicating whether the frame is removed.</summary>
    public bool IsActive => _hook.IsActive;

    /// <summary>Gives the window its frame back the next time Windows measures it.</summary>
    public void Dispose() => _hook.Dispose();

    // The answer 0 keeps the proposed area, which is the whole window. Only when wParam is set is
    // the answer used for the content.
    private static bool OnMessage(WindowMessage message) =>
        message.Id == NativeMethods.FrameSizeMessage && message.WParam != 0;
}
