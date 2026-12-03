using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DeskDuck.Platform;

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

    /// <summary>A setting of Windows has changed, for example the position of the taskbar.</summary>
    internal const uint SettingChangeMessage = 0x001A;

    /// <summary>The time or the time zone of Windows has changed.</summary>
    internal const uint TimeChangeMessage = 0x001E;

    /// <summary>The resolution has changed, or a monitor was added or removed.</summary>
    internal const uint DisplayChangeMessage = 0x007E;

    /// <summary>The display scaling of the window has changed.</summary>
    internal const uint DpiChangeMessage = 0x02E0;

    /// <summary>Windows asks how much of the window is frame and how much is content.</summary>
    internal const uint FrameSizeMessage = 0x0083;

    /// <summary>A hotkey was pressed.</summary>
    internal const uint HotkeyMessage = 0x0312;

    /// <summary>The message of the icon in the notification area. Its number is chosen by the app.</summary>
    internal const uint TrayMessage = 0x8001;

    /// <summary>Combines two regions so that the result covers both.</summary>
    internal const int CombineBoth = 2;

    private const uint ErrorIcon = 0x00000010;
    private const uint ImageIcon = 1;
    private const uint LoadFromFile = 0x0010;
    private const int SmallIconWidth = 49;
    private const int SmallIconHeight = 50;

    /// <summary>Handles the messages of a window.</summary>
    internal delegate nint SubclassProcedure(
        nint window, uint message, nint wParam, nint lParam, nuint subclassId, nuint referenceData);

    /// <summary>Shows an error message. It also works when WinUI is not ready yet.</summary>
    /// <param name="title">The title.</param>
    /// <param name="text">The text.</param>
    internal static void ShowError(string title, string text) => _ = MessageBox(0, text, title, ErrorIcon);

    /// <summary>Loads an icon in the size of the notification area.</summary>
    /// <param name="file">The icon file.</param>
    /// <param name="window">A window on the monitor that decides the scaling.</param>
    internal static nint LoadSmallIcon(string file, nint window)
    {
        uint dpi = GetDpiForWindow(window);
        return LoadImage(
            0,
            file,
            ImageIcon,
            GetSystemMetricsForDpi(SmallIconWidth, dpi),
            GetSystemMetricsForDpi(SmallIconHeight, dpi),
            LoadFromFile);
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint LoadImage(nint instance, string name, uint type, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyIcon(nint icon);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyMenu(nint menu);

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AppendMenu(nint menu, uint flags, nuint item, string? text);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int GetMenuItemCount(nint menu);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool Shell_NotifyIcon(uint message, ref TrayIconData data);

    [LibraryImport("shell32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int SHQueryUserNotificationState(out int state);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int GetCurrentPackageFullName(ref uint length, nint name);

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

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetWindowPos(
        nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int DwmSetWindowAttribute(nint window, uint attribute, in int value, uint size);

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

    /// <summary>The icon in the notification area (NOTIFYICONDATAW).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct TrayIconData
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public nint Icon;
        public ToolTipText ToolTip;
        public uint State;
        public uint StateMask;
        public InfoText Info;
        public uint Version;
        public InfoTitleText InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

#pragma warning disable S1144 // The runtime repeats the field of an inline array. It is never used by name.
    /// <summary>A text with a fixed length. It ends with a zero.</summary>
    [InlineArray(Length)]
    internal struct ToolTipText
    {
        public const int Length = 128;

        private ushort _first;
    }

    /// <summary>A text with a fixed length. It ends with a zero.</summary>
    [InlineArray(256)]
    internal struct InfoText
    {
        private ushort _first;
    }

    /// <summary>A text with a fixed length. It ends with a zero.</summary>
    [InlineArray(64)]
    internal struct InfoTitleText
    {
        private ushort _first;
    }
#pragma warning restore S1144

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
