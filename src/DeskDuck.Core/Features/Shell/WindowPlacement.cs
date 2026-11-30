using DeskDuck.Core.Features.Movement;

namespace DeskDuck.Core.Features.Shell;

/// <summary>Keeps windows completely on the screen.</summary>
public static class WindowPlacement
{
    /// <summary>
    /// Moves and shrinks a window so that it fits. Otherwise, the buttons at the bottom could not
    /// be reached on a small or highly scaled display.
    /// </summary>
    /// <param name="screen">The usable part of the screen.</param>
    /// <param name="window">The wanted position and size.</param>
    /// <returns>The possible position and size.</returns>
    public static ScreenArea Fit(ScreenArea screen, ScreenArea window)
    {
        int width = Math.Min(window.Width, screen.Width);
        int height = Math.Min(window.Height, screen.Height);

        return new ScreenArea(
            Math.Clamp(window.X, screen.X, screen.X + screen.Width - width),
            Math.Clamp(window.Y, screen.Y, screen.Y + screen.Height - height),
            width,
            height);
    }
}
