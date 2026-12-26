using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Platform;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.Graphics;

namespace DeskDuck.Desktop.Features.Shell;

/// <summary>
/// Lets the user drag the character with the mouse, a finger or a pen. A right click, holding
/// the finger and tapping open the menu. The character stands still in the meantime.
/// </summary>
internal sealed class CharacterPointerController
{
    /// <summary>How far a pointer has to move, in effective pixels, before it counts as dragging.</summary>
    private const double DragDistance = 4;

    private readonly FrameworkElement _character;
    private readonly AppWindow _window;
    private readonly IDuckMovementController _movement;
    private readonly AppMenu _menu;
    private readonly Action _dragged;
    private readonly Action _positionChanged;

    // Where the pointer and the window were when the character was touched.
    private PointInt32? _pointerStart;
    private PointInt32 _windowStart;
    private bool _isDragging;
    private bool _isMenuOpen;

    /// <summary>
    /// Initializes a new instance of the <see cref="CharacterPointerController"/> class.
    /// </summary>
    /// <param name="character">The picture of the character.</param>
    /// <param name="window">The window that is dragged.</param>
    /// <param name="movement">The movement to pause.</param>
    /// <param name="menu">The menu.</param>
    /// <param name="dragged">Called after each step while dragging, so the speech bubble can follow at once.</param>
    /// <param name="positionChanged">Called after dragging, before the character moves on its own again.</param>
    public CharacterPointerController(
        FrameworkElement character,
        AppWindow window,
        IDuckMovementController movement,
        AppMenu menu,
        Action dragged,
        Action positionChanged)
    {
        _character = character;
        _window = window;
        _movement = movement;
        _menu = menu;
        _dragged = dragged;
        _positionChanged = positionChanged;

        character.PointerPressed += OnPressed;
        character.PointerMoved += OnMoved;
        character.PointerReleased += OnReleased;

        // Windows can take the pointer away at any time, for example for a UAC prompt. In that
        // case there is no "released" event, and the character would stay frozen.
        character.PointerCaptureLost += OnCaptureLost;

        // Raised by a right click, by holding a finger or pen, and by the menu key.
        character.ContextRequested += OnContextRequested;
        character.Tapped += OnTapped;
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        bool isLeftButton = e.GetCurrentPoint(null).Properties.IsLeftButtonPressed;
        if (_pointerStart is not null || !isLeftButton || !_character.CapturePointer(e.Pointer))
            return;

        _pointerStart = GetScreenPosition(e);
        _windowStart = _window.Position;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_pointerStart is not { } start)
            return;

        PointInt32 current = GetScreenPosition(e);
        int x = current.X - start.X;
        int y = current.Y - start.Y;

        if (!_isDragging)
        {
            // Fingers always move a little. Without this limit, holding one would never open the menu.
            double distance = DragDistance * _character.XamlRoot.RasterizationScale;
            if ((x * x) + (y * y) < distance * distance)
                return;

            // The character may have walked on since it was touched.
            _isDragging = true;
            _movement.Pause();
            _windowStart = _window.Position;
        }

        _window.Move(new PointInt32(_windowStart.X + x, _windowStart.Y + y));
        _dragged();
    }

    /// <summary>Returns the position of the pointer on the screen in physical pixels.</summary>
    private PointInt32 GetScreenPosition(PointerRoutedEventArgs e)
    {
        // The window moves together with the pointer, so a position inside the window can be
        // outdated. For the mouse, Windows knows the exact one. Fingers and pens have no cursor.
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse
            && NativeMethods.GetCursorPos(out NativeMethods.ScreenPoint cursor))
        {
            return new PointInt32(cursor.X, cursor.Y);
        }

        Point point = e.GetCurrentPoint(null).Position;
        double scale = _character.XamlRoot.RasterizationScale;
        return new PointInt32(
            _window.Position.X + (int)Math.Round(point.X * scale),
            _window.Position.Y + (int)Math.Round(point.Y * scale));
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e) => _character.ReleasePointerCapture(e.Pointer);

    // Also raised after a normal release, so dragging ends in exactly one place.
    private void OnCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _pointerStart = null;
        if (!_isDragging)
            return;

        _isDragging = false;
        _positionChanged();
        ContinueMovement();
    }

    private void OnContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        OpenMenu();
    }

    // With a finger or pen, a tap is easier than holding. A left click with the mouse does nothing.
    private void OnTapped(object sender, TappedRoutedEventArgs e)
    {
        if (e.PointerDeviceType != PointerDeviceType.Mouse)
            OpenMenu();
    }

    private void OpenMenu()
    {
        // Holding a finger can be reported as a tap as well.
        if (_isMenuOpen || _isDragging)
            return;

        // Opens as its own window, so it is not cut off at the edge of the overlay.
        MenuFlyout flyout = new() { ShouldConstrainToRootBounds = false };
        foreach (MenuEntry entry in _menu.Build())
            flyout.Items.Add(Create(entry));

        flyout.Closed += (_, _) =>
        {
            _isMenuOpen = false;
            ContinueMovement();
        };

        _isMenuOpen = true;
        _movement.Pause();
        flyout.ShowAt(_character, new FlyoutShowOptions { Placement = FlyoutPlacementMode.Auto });
    }

    private static MenuFlyoutItemBase Create(MenuEntry entry) => entry switch
    {
        MenuCommand command => CreateItem(command),
        MenuGroup group => CreateGroup(group),
        MenuSeparator => new MenuFlyoutSeparator(),
    };

    private static MenuFlyoutItem CreateItem(MenuCommand command)
    {
        MenuFlyoutItem item = command.IsChecked
            ? new ToggleMenuFlyoutItem { IsChecked = true }
            : new MenuFlyoutItem();
        item.Text = command.Text;
        item.Click += (_, _) => command.Execute();
        return item;
    }

    private static MenuFlyoutSubItem CreateGroup(MenuGroup group)
    {
        MenuFlyoutSubItem item = new() { Text = group.Text };
        foreach (MenuEntry entry in group.Entries)
            item.Items.Add(Create(entry));

        return item;
    }

    private void ContinueMovement()
    {
        PointInt32 position = _window.Position;
        _movement.Resume(position.X, position.Y);
    }
}
