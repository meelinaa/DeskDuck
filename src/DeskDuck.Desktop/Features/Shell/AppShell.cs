using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Reminders;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Desktop.Common;
using DeskDuck.Desktop.Features.Chat;
using DeskDuck.Desktop.Features.Notifications;
using DeskDuck.Desktop.Features.Settings;
using DeskDuck.Desktop.Features.Timers;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace DeskDuck.Desktop.Features.Shell;

/// <summary>
/// Opens the windows in the middle of the screen. While one of them is open, the character sits
/// on its corner.
/// </summary>
/// <param name="createChat">Creates the view model for a new chat window.</param>
/// <param name="createHistory">Creates the view model for a new notification window.</param>
/// <param name="createFocus">Creates the view model of the focus timer.</param>
/// <param name="createReminders">Creates the view model of the reminders.</param>
/// <param name="createSettings">Creates the view model for a new settings window.</param>
/// <param name="movement">The movement of the character.</param>
public sealed class AppShell(
    Func<ChatViewModel> createChat,
    Func<HistoryViewModel> createHistory,
    Func<FocusViewModel> createFocus,
    Func<RemindersViewModel> createReminders,
    Func<SettingsViewModel> createSettings,
    IDuckMovementController movement) : IAppShell
{
    // The last one is the one the character sits on.
    private readonly List<(WindowKind Kind, Window Window)> _windows = [];
    private CharacterWindow? _character;

    /// <summary>Connects the main window. Call this once, before any window is opened.</summary>
    /// <param name="character">The main window.</param>
    public void Attach(CharacterWindow character)
    {
        ArgumentNullException.ThrowIfNull(character);

        _character = character;
        character.Closed += (_, _) =>
        {
            // Cleared first, so closing the other windows does not make the character move again.
            _character = null;
            foreach ((_, Window window) in _windows.ToArray())
                window.Close();
        };
    }

    /// <inheritdoc/>
    public void Open(WindowKind window) => Run(character =>
    {
        // An open window stays where the user put it.
        int index = _windows.FindIndex(item => item.Kind == window);
        if (index >= 0)
            _windows[index].Window.Activate();
        else
            OpenNew(window, character);
    });

    /// <inheritdoc/>
    public void BringBackCharacter() => Run(character => character.BringBack());

    /// <inheritdoc/>
    public void Shutdown() => Run(character => character.Close());

    /// <summary>Runs an action on the user interface thread. Requests can come from any thread.</summary>
    private void Run(Action<CharacterWindow> action) => _character?.DispatcherQueue.TryEnqueue(() =>
    {
        if (_character is { } character)
            action(character);
    });

    private void OpenNew(WindowKind kind, CharacterWindow character)
    {
        Window window = kind switch
        {
            WindowKind.Chat => new ChatWindow(createChat()),
            WindowKind.Notifications => new NotificationsWindow(createHistory()),
            WindowKind.Timers => new TimersWindow(createFocus(), createReminders()),
            WindowKind.Settings => new SettingsWindow(createSettings()),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "There is no such window."),
        };

        // In the middle of the monitor with the character. After a click on the character, this is
        // where the user is looking. Before, Windows chose the place, usually the top left corner.
        window.MoveToCenter(DisplayArea.GetFromWindowId(character.AppWindow.Id, DisplayAreaFallback.Primary));

        AppWindow appWindow = window.AppWindow;
        _windows.Add((kind, window));

        appWindow.Changed += OnWindowChanged;
        window.Closed += (_, _) =>
        {
            appWindow.Changed -= OnWindowChanged;
            _windows.RemoveAll(item => item.Window == window);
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
        if (_character is not { } character)
            return;

        PointInt32 center = character.CharacterCenter;
        movement.TeleportTo(window.Position.X - center.X, window.Position.Y - center.Y);
    }

    private void ContinueAfterClosing()
    {
        if (_character?.AppWindow is not { } character)
            return;

        // The character may have been sitting on the window that was just closed.
        if (_windows is [.., (_, Window remaining)])
        {
            SitOnCorner(remaining.AppWindow);
            return;
        }

        PointInt32 position = character.Position;
        movement.Start(position.X, position.Y);
    }
}
