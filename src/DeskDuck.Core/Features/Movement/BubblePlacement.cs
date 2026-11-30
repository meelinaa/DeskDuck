namespace DeskDuck.Core.Features.Movement;

/// <summary>
/// Finds a place for the speech bubble. It has its own window, so the character can walk up to the
/// edges of the screen while the bubble always stays completely visible.
/// </summary>
public static class BubblePlacement
{
    /// <summary>Returns the top-left corner of the bubble: above the character, or below if there is no room.</summary>
    /// <param name="screen">The usable part of the screen.</param>
    /// <param name="character">The area of the character.</param>
    /// <param name="width">The width of the bubble.</param>
    /// <param name="height">The height of the bubble.</param>
    /// <param name="gap">The distance between the character and the bubble.</param>
    public static (int X, int Y) Calculate(
        ScreenArea screen,
        ScreenArea character,
        int width,
        int height,
        int gap)
    {
        int above = character.Y - gap - height;
        int below = character.Y + character.Height + gap;

        return (
            KeepInside(character.X + ((character.Width - width) / 2), width, screen.X, screen.Width),
            KeepInside(above >= screen.Y ? above : below, height, screen.Y, screen.Height));
    }

    private static int KeepInside(int position, int size, int start, int length) =>
        Math.Clamp(position, start, Math.Max(start, start + length - size));
}
