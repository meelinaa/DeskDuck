using System.Runtime.InteropServices;

namespace DeskDuck.Platform.Tests;

/// <summary>A real but invisible window. Use it on one thread only.</summary>
internal sealed partial class TestWindow : IDisposable
{
    public TestWindow(uint style = 0, int width = 0, int height = 0)
    {
        Handle = CreateWindowEx(0, "STATIC", "DeskDuck test", style, 0, 0, width, height, 0, 0, 0, 0);
        Assert.NotEqual(0, Handle);
    }

    public nint Handle { get; }

    /// <summary>Sends a message to the window and waits for the result.</summary>
    public nint Send(uint message, nint wParam = 0, nint lParam = 0) => SendMessage(Handle, message, wParam, lParam);

    public void Dispose() => DestroyWindow(Handle);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint CreateWindowEx(
        uint extendedStyle,
        string className,
        string title,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);
}
