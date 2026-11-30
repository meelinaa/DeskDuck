using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Desktop.Features.Chat;
using DeskDuck.Desktop.Features.Settings;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace DeskDuck.Desktop.Features.Shell;

/// <summary>
/// Opens the chat and settings windows. While one of them is open, the duck sits on its corner.
/// </summary>
/// <param name="createChatViewModel">Creates the view model for a new chat window.</param>
/// <param name="createSettingsViewModel">Creates the view model for a new settings window.</param>
/// <param name="movement">The movement of the duck.</param>
public sealed class DuckWindowManager(
    Func<ChatViewModel> createChatViewModel,
    Func<SettingsViewModel> createSettingsViewModel,
    IDuckMovementController movement) : IDuckWindowManager
{
    private Window? _duckWindow;
    private Window? _chatWindow;
    private Window? _settingsWindow;

    /// <summary>Connects the overlay window. Call this once, before any window is opened.</summary>
    /// <param name="duckWindow">The overlay window.</param>
    public void Attach(Window duckWindow)
    {
        ArgumentNullException.ThrowIfNull(duckWindow);

        _duckWindow = duckWindow;
        duckWindow.Closed += (_, _) =>
        {
            // Cleared first, so closing the other windows does not make the duck move again.
            _duckWindow = null;
            _chatWindow?.Close();
            _settingsWindow?.Close();
        };
    }

    /// <inheritdoc/>
    public void OpenChatWindow() => Open(
        _chatWindow,
        () => new ChatWindow(createChatViewModel()),
        window => _chatWindow = window);

    /// <inheritdoc/>
    public void OpenSettingsWindow() => Open(
        _settingsWindow,
        () => new SettingsWindow(createSettingsViewModel()),
        window => _settingsWindow = window);

    /// <inheritdoc/>
    public void Shutdown() => _duckWindow?.Close();

    private void Open(Window? current, Func<Window> create, Action<Window?> setCurrent)
    {
        if (_duckWindow is null)
            return;

        if (current is not null)
        {
            current.Activate();
            return;
        }

        Window window = create();
        AppWindow appWindow = window.AppWindow;
        setCurrent(window);

        appWindow.Changed += OnWindowChanged;
        window.Closed += (_, _) =>
        {
            appWindow.Changed -= OnWindowChanged;
            setCurrent(null);
            ContinueAfterClosing();
        };

        movement.Stop();
        window.Activate();
        SitOnCorner(appWindow);
    }

    private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidPositionChange)
            SitOnCorner(sender);
    }

    private void SitOnCorner(AppWindow window)
    {
        if (_duckWindow?.AppWindow is not { } duck)
            return;

        movement.TeleportTo(
            window.Position.X - (duck.Size.Width / 2.0),
            window.Position.Y - (duck.Size.Height / 2.0));
    }

    private void ContinueAfterClosing()
    {
        if (_duckWindow?.AppWindow is not { } duck)
            return;

        // The duck may have been sitting on the window that was just closed.
        if ((_chatWindow ?? _settingsWindow) is { } remaining)
        {
            SitOnCorner(remaining.AppWindow);
            return;
        }

        PointInt32 position = duck.Position;
        movement.Start(position.X, position.Y);
    }
}
