using System.ComponentModel;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Localization;
using DeskDuck.Desktop.Common;
using DeskDuck.Platform;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Windows.Graphics;

namespace DeskDuck.Desktop.Features.Shell;

/// <summary>Creates the connection between the app and Windows.</summary>
/// <param name="menu">The menu.</param>
/// <param name="shell">Brings the character back.</param>
/// <param name="doNotDisturb">Is mentioned in the tooltip of the icon.</param>
/// <param name="notifications">Reports hotkeys that are already in use.</param>
/// <param name="options">The hotkeys.</param>
/// <param name="loggerFactory">Creates the logger.</param>
public sealed class ShellIntegrationFactory(
    AppMenu menu,
    IAppShell shell,
    IDoNotDisturb doNotDisturb,
    INotificationCenter notifications,
    IOptionsMonitor<HotkeyOptions> options,
    ILoggerFactory loggerFactory)
{
    /// <summary>Creates the hotkeys and the icon. Call it on the user interface thread.</summary>
    /// <param name="window">The window that receives the messages.</param>
    /// <param name="getMenuPosition">Returns where the hotkey opens the menu.</param>
    internal ShellIntegration Create(nint window, Func<PointInt32> getMenuPosition) => new(
        window,
        getMenuPosition,
        menu,
        shell,
        doNotDisturb,
        notifications,
        options,
        loggerFactory.CreateLogger<ShellIntegration>());
}

/// <summary>
/// The hotkeys and the icon in the notification area. With them, the app can be used without
/// clicking the character. Changed hotkeys apply immediately.
/// </summary>
public sealed partial class ShellIntegration : IDisposable
{
    private readonly nint _window;
    private readonly Func<PointInt32> _getMenuPosition;
    private readonly AppMenu _menu;
    private readonly IAppShell _shell;
    private readonly IDoNotDisturb _doNotDisturb;
    private readonly INotificationCenter _notifications;
    private readonly ILogger<ShellIntegration> _logger;
    private readonly IDisposable? _optionsRegistration;
    private readonly HotkeyRegistry _hotkeys;
    private readonly TrayIcon _icon;
    private readonly UiThread _uiThread = new();

    /// <summary>Initializes a new instance of the <see cref="ShellIntegration"/> class.</summary>
    /// <param name="window">The window that receives the messages.</param>
    /// <param name="getMenuPosition">Returns where the hotkey opens the menu.</param>
    /// <param name="menu">The menu.</param>
    /// <param name="shell">Brings the character back.</param>
    /// <param name="doNotDisturb">Is mentioned in the tooltip of the icon.</param>
    /// <param name="notifications">Reports hotkeys that are already in use.</param>
    /// <param name="options">The hotkeys.</param>
    /// <param name="logger">The logger.</param>
    internal ShellIntegration(
        nint window,
        Func<PointInt32> getMenuPosition,
        AppMenu menu,
        IAppShell shell,
        IDoNotDisturb doNotDisturb,
        INotificationCenter notifications,
        IOptionsMonitor<HotkeyOptions> options,
        ILogger<ShellIntegration> logger)
    {
        _window = window;
        _getMenuPosition = getMenuPosition;
        _menu = menu;
        _shell = shell;
        _doNotDisturb = doNotDisturb;
        _notifications = notifications;
        _logger = logger;

        _icon = new TrayIcon(window, WindowExtensions.IconFile, GetToolTip(), ShowMenu);
        if (!_icon.IsVisible)
            LogIconNotVisible();

        _hotkeys = new HotkeyRegistry(window);
        Register(options.CurrentValue);

        _optionsRegistration = options.OnChange(changed => _uiThread.Run(() => Register(changed)));
        _doNotDisturb.Changed += UpdateToolTip;
        AppLanguage.Changed += UpdateToolTip;
    }

    /// <summary>Handles messages for the hotkeys and the icon.</summary>
    /// <param name="message">The message.</param>
    /// <returns><c>true</c> when the message was handled.</returns>
    internal bool Handle(WindowMessage message) => _hotkeys.Handle(message) || _icon.Handle(message);

    /// <summary>Removes the icon and releases the hotkeys.</summary>
    public void Dispose()
    {
        _optionsRegistration?.Dispose();
        _doNotDisturb.Changed -= UpdateToolTip;
        AppLanguage.Changed -= UpdateToolTip;
        _hotkeys.Dispose();
        _icon.Dispose();
    }

    private void Register(HotkeyOptions options)
    {
        _hotkeys.Clear();

        if (options.BringBackEnabled)
            Register(options.BringBack, _shell.BringBackCharacter);

        if (options.MenuEnabled)
            Register(options.Menu, ShowMenuAtCharacter);
    }

    private void Register(string text, Action action)
    {
        if (!HotkeyGesture.TryParse(text, out HotkeyGesture? gesture))
            return;

        try
        {
            _hotkeys.Add(gesture, action);
        }
        catch (Win32Exception ex)
        {
            // The app works without the hotkey, so this is not a reason to stop.
            LogHotkeyUnavailable(ex, text);
            _notifications.Post(AppMessages.Create(
                Strings.HotkeyUnavailable(text), NotificationSeverity.Warning));
        }
    }

    private void ShowMenuAtCharacter()
    {
        PointInt32 position = _getMenuPosition();
        ShowMenu(position.X, position.Y);
    }

    private void ShowMenu(int x, int y) => PopupMenu.Show(_window, _menu.Build(), x, y);

    private void UpdateToolTip() => _uiThread.Run(() => _icon.SetToolTip(GetToolTip()));

    private string GetToolTip() => _doNotDisturb.IsActive ? $"DeskDuck – {Strings.DoNotDisturb}" : "DeskDuck";

    [LoggerMessage(Level = LogLevel.Warning, Message = "The hotkey {Hotkey} is not available")]
    private partial void LogHotkeyUnavailable(Exception exception, string hotkey);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The icon in the notification area is not visible yet; it appears when the taskbar is ready")]
    private partial void LogIconNotVisible();
}
