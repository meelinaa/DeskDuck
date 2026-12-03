using System.Runtime.InteropServices;

namespace DeskDuck.Platform.Tests;

// While Visual Studio debugged the app, Windows drew a border, rounded corners and a light line
// around the speech bubble. They belong to the frame that the overlays no longer have.
public sealed partial class FramelessWindowTests
{
    // WS_POPUP | WS_THICKFRAME: invisible, but with a frame for resizing, like the overlays.
    private const uint ResizableStyle = 0x80040000;

    private const uint CornerAttribute = 33;
    private const int SquareCorners = 1;

    [Fact]
    public void Content_FillsTheWholeWindow()
    {
        using TestWindow window = new(ResizableStyle, 300, 200);
        Assert.NotEqual(GetWindowArea(window.Handle), GetContentArea(window.Handle));

        using FramelessWindow frameless = new(window.Handle);

        Assert.True(frameless.IsActive);
        Assert.Equal(GetWindowArea(window.Handle), GetContentArea(window.Handle));
    }

    // Windows 10 does not know the attribute and does not round corners either.
    [Fact]
    public void Corners_AreNotRounded()
    {
        using TestWindow window = new(ResizableStyle, 300, 200);
        using FramelessWindow frameless = new(window.Handle);

        if (DwmGetWindowAttribute(window.Handle, CornerAttribute, out int corners, sizeof(int)) == 0)
            Assert.Equal(SquareCorners, corners);
    }

    private static (int Left, int Top, int Right, int Bottom) GetWindowArea(nint window)
    {
        Assert.True(NativeMethods.GetWindowRect(window, out NativeMethods.ScreenRectangle area));
        return (area.Left, area.Top, area.Right, area.Bottom);
    }

    private static (int Left, int Top, int Right, int Bottom) GetContentArea(nint window)
    {
        // Left, top, right and bottom. The content always starts at 0, 0.
        int[] content = new int[4];
        Assert.True(GetClientRect(window, content));
        NativeMethods.ScreenPoint origin = default;
        Assert.True(NativeMethods.ClientToScreen(window, ref origin));
        return (origin.X, origin.Y, origin.X + content[2], origin.Y + content[3]);
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, [Out] int[] rectangle);

    [LibraryImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, uint size);
}
