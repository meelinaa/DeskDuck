namespace DeskDuck.Core.Features.Movement;

/// <summary>
/// Moves the duck across the desktop on its own. It only calculates positions; the user
/// interface listens to <see cref="PositionChanged"/> and moves the actual window.
/// All members are thread-safe. Events can be raised on a background thread.
/// </summary>
public interface IDuckMovementController
{
    /// <summary>Raised when the duck's behavior changes, for example from waiting to walking.</summary>
    event Action<DuckState>? StateChanged;

    /// <summary>Raised with the new top-left corner (x, y) of the duck window.</summary>
    event Action<int, int>? PositionChanged;

    /// <summary>
    /// Sets the area the duck may use. Call it before <see cref="Start"/>, and again whenever the
    /// duck changes monitors or the resolution changes.
    /// </summary>
    /// <param name="area">The usable part of the screen.</param>
    /// <param name="duckWidth">The width of the duck window.</param>
    /// <param name="duckHeight">The height of the duck window.</param>
    void SetArea(ScreenArea area, int duckWidth, int duckHeight);

    /// <summary>Starts the movement from the given position, also after <see cref="Stop"/>.</summary>
    /// <param name="currentX">The current x position of the window.</param>
    /// <param name="currentY">The current y position of the window.</param>
    void Start(double currentX, double currentY);

    /// <summary>Stops the movement until <see cref="Start"/> is called.</summary>
    void Stop();

    /// <summary>Holds the duck in place, for example while it is dragged.</summary>
    void Pause();

    /// <summary>Releases the duck after <see cref="Pause"/> at its new position.</summary>
    /// <param name="currentX">The current x position of the window.</param>
    /// <param name="currentY">The current y position of the window.</param>
    void Resume(double currentX, double currentY);

    /// <summary>Moves the duck instantly. A walking or waiting duck starts a new wait there.</summary>
    /// <param name="x">The new x position.</param>
    /// <param name="y">The new y position.</param>
    void TeleportTo(double x, double y);
}
