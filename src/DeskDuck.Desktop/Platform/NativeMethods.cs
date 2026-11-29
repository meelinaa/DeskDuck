using System.Runtime.InteropServices;

namespace DeskDuck.Desktop.Platform;

/// <summary>The Windows API functions used by the application.</summary>
/// <remarks>
/// Every function is only loaded from the system folder, so a manipulated DLL next to the
/// application is never used. This cannot be set for the whole assembly: the Windows App Runtime
/// bootstrapper is compiled into it and has to load its DLL from the application folder.
/// </remarks>
internal static partial class NativeMethods
{
    internal const int ExtendedStyleIndex = -20;
    internal const int ToolWindowStyle = 0x00000080;
    internal const int LayeredStyle = 0x00080000;
    internal const int NoActivateStyle = 0x08000000;

    internal const uint DisplayChangeMessage = 0x007E;
    internal const uint HotkeyMessage = 0x0312;

    internal const uint AltModifier = 0x0001;
    internal const uint ControlModifier = 0x0002;
    internal const uint ShiftModifier = 0x0004;

    /// <summary>Do not repeat the hotkey while its keys are held down.</summary>
    internal const uint NoRepeatModifier = 0x4000;

    internal const uint KeyD = 0x44;

    /// <summary>Combines two regions so that the result covers both.</summary>
    internal const int CombineBoth = 2;

    private const uint ErrorIcon = 0x00000010;

    /// <summary>Handles the messages of a window.</summary>
    internal delegate nint SubclassProcedure(
        nint window, uint message, nint wParam, nint lParam, nuint subclassId, nuint referenceData);

    /// <summary>Shows an error message. It also works when WinUI is not ready yet.</summary>
    /// <param name="title">The title.</param>
    /// <param name="text">The text.</param>
    internal static void ShowError(string title, string text) => _ = MessageBox(0, text, title, ErrorIcon);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int GetWindowLong(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int SetWindowLong(nint window, int index, int value);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetCursorPos(out ScreenPoint point);

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetWindowRect(nint window, out ScreenRectangle rectangle);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ClientToScreen(nint window, ref ScreenPoint point);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int SetWindowRgn(
        nint window, nint region, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint CreateRectRgn(int left, int top, int right, int bottom);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int CombineRgn(nint target, nint first, nint second, int mode);

    [LibraryImport("gdi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DeleteObject(nint handle);

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnregisterHotKey(nint window, int id);

    [LibraryImport("comctl32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetWindowSubclass(
        nint window, SubclassProcedure procedure, nuint subclassId, nuint referenceData);

    [LibraryImport("comctl32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool RemoveWindowSubclass(
        nint window, SubclassProcedure procedure, nuint subclassId);

    [LibraryImport("comctl32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint DefSubclassProc(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int MessageBox(nint owner, string text, string caption, uint type);

    /// <summary>A point in screen pixels (POINT).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    /// <summary>A rectangle in screen pixels (RECT).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ScreenRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>A 64-bit time value in two parts (FILETIME).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileTime
    {
        public uint Low;
        public uint High;

        public readonly ulong ToUInt64() => ((ulong)High << 32) | Low;
    }

    /// <summary>Memory information (MEMORYSTATUSEX). <see cref="Length"/> must be set by the caller.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}
