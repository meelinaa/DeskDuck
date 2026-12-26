using DeskDuck.Core.Features.Movement;

namespace DeskDuck.Core.Features.Shell;

/// <summary>Places windows in the middle of the screen, completely visible.</summary>
public static class WindowPlacement
{
    /// <summary>
    /// Returns the position and size of a window in the middle of the screen. A window that is too
    /// large is made smaller. Otherwise, the buttons at the bottom could not be reached on a small
    /// or highly scaled display.
    /// </summary>
    /// <param name="screen">The usable part of the screen.</param>
    /// <param name="width">The wanted width.</param>
    /// <param name="height">The wanted height.</param>
    /// <returns>The position and size.</returns>
    public static ScreenArea Center(ScreenArea screen, int width, int height)
    {
        int fittingWidth = Math.Min(width, screen.Width);
        int fittingHeight = Math.Min(height, screen.Height);

        return new ScreenArea(
            screen.X + ((screen.Width - fittingWidth) / 2),
            screen.Y + ((screen.Height - fittingHeight) / 2),
            fittingWidth,
            fittingHeight);
    }
}
