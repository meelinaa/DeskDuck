using DeskDuck.Core.Features.Movement;

namespace DeskDuck.Core.UnitTests.Movement;

public sealed class BubblePlacementTests
{
    private const int Width = 200;
    private const int Height = 80;
    private const int Gap = 10;

    private static readonly ScreenArea Screen = new(0, 0, 1000, 800);

    [Theory]
    // Above the character, in its middle.
    [InlineData(500, 400, 450, 310)]
    // At the left and the right edge.
    [InlineData(0, 400, 0, 310)]
    [InlineData(900, 400, 800, 310)]
    // Below the character if there is no room above.
    [InlineData(500, 90, 450, 0)]
    [InlineData(500, 89, 450, 199)]
    [InlineData(0, 0, 0, 110)]
    public void Bubble_IsNextToTheCharacter(int x, int y, int expectedX, int expectedY) =>
        Assert.Equal((expectedX, expectedY), Place(Screen, x, y));

    // Also for monitors to the left of or above the main monitor.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-2560, -300)]
    [InlineData(1920, 200)]
    public void Bubble_IsAlwaysCompletelyVisible(int originX, int originY)
    {
        ScreenArea screen = new(originX, originY, 1000, 800);

        for (int x = originX - 50; x <= originX + 1000; x += 30)
        {
            for (int y = originY - 50; y <= originY + 800; y += 30)
            {
                (int bubbleX, int bubbleY) = Place(screen, x, y);
                Assert.InRange(bubbleX, originX, originX + 1000 - Width);
                Assert.InRange(bubbleY, originY, originY + 800 - Height);
            }
        }
    }

    [Fact]
    public void BubbleLargerThanTheScreen_StartsAtItsCorner() =>
        Assert.Equal((5, 6), Place(new ScreenArea(5, 6, 100, 50), 20, 20));

    private static (int X, int Y) Place(ScreenArea screen, int x, int y) =>
        BubblePlacement.Calculate(screen, new ScreenArea(x, y, 100, 100), Width, Height, Gap);
}
