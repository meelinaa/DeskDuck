using DeskDuck.Core.Features.Movement;
using DeskDuck.Desktop.Platform;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;

namespace DeskDuck.Desktop.Features.Shell;

/// <summary>
/// Handles the mouse on the duck: the left button drags it, the right button opens the menu.
/// The duck stands still in the meantime.
/// </summary>
internal sealed class DuckPointerController
{
    private readonly FrameworkElement _duck;
    private readonly AppWindow _window;
    private readonly IDuckMovementController _movement;
    private readonly Action _positionChanged;

    private bool _isDragging;
    private PointInt32 _windowStart;
    private NativeMethods.ScreenPoint _cursorStart;

    /// <summary>
    /// Initializes a new instance of the <see cref="DuckPointerController"/> class.
    /// </summary>
    /// <param name="duck">The duck, with its menu as attached flyout.</param>
    /// <param name="window">The window that is dragged.</param>
    /// <param name="movement">The movement to pause.</param>
    /// <param name="positionChanged">Called after dragging, before the duck moves on its own again.</param>
    public DuckPointerController(
        FrameworkElement duck,
        AppWindow window,
        IDuckMovementController movement,
        Action positionChanged)
    {
        _duck = duck;
        _window = window;
        _movement = movement;
        _positionChanged = positionChanged;

        duck.PointerPressed += OnPressed;
        duck.PointerMoved += OnMoved;
        duck.PointerReleased += OnReleased;

        // Windows can take the mouse away at any time, for example for a UAC prompt. In that case
        // there is no "released" event, and the duck would stay frozen.
        duck.PointerCaptureLost += OnCaptureLost;

        if (FlyoutBase.GetAttachedFlyout(duck) is { } menu)
            menu.Closed += (_, _) => ContinueMovement();
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_isDragging)
            return;

        PointerPointProperties button = e.GetCurrentPoint(_duck).Properties;
        if (button.IsRightButtonPressed)
            OpenMenu();
        else if (button.IsLeftButtonPressed && e.Pointer.PointerDeviceType == PointerDeviceType.Mouse)
            StartDragging(e.Pointer);
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        // Screen coordinates are used because the window moves together with the mouse.
        if (!_isDragging || !NativeMethods.GetCursorPos(out NativeMethods.ScreenPoint cursor))
            return;

        _window.Move(new PointInt32(
            _windowStart.X + cursor.X - _cursorStart.X,
            _windowStart.Y + cursor.Y - _cursorStart.Y));
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e) => _duck.ReleasePointerCapture(e.Pointer);

    // Also raised after a normal release, so dragging ends in exactly one place.
    private void OnCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        _positionChanged();
        ContinueMovement();
    }

    private void StartDragging(Pointer pointer)
    {
        if (!NativeMethods.GetCursorPos(out _cursorStart) || !_duck.CapturePointer(pointer))
            return;

        _isDragging = true;
        _movement.Pause();
        _windowStart = _window.Position;
    }

    private void OpenMenu()
    {
        if (FlyoutBase.GetAttachedFlyout(_duck) is not { } menu)
            return;

        _movement.Pause();
        menu.ShowAt(_duck);
    }

    private void ContinueMovement()
    {
        PointInt32 position = _window.Position;
        _movement.Resume(position.X, position.Y);
    }
}
