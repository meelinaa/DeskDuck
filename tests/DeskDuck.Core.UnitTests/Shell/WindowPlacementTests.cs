using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Shell;

namespace DeskDuck.Core.UnitTests.Shell;

public sealed class WindowPlacementTests
{
    // A display with 1920 × 1080 pixels, a scaling of 150 % and the taskbar at the bottom.
    private static readonly ScreenArea Laptop = new(0, 0, 1920, 1008);

    [Theory]
    // There is enough room.
    [InlineData(100, 100, 600, 500, 100, 100, 600, 500)]
    // Too far to the right and too low.
    [InlineData(1800, 900, 600, 500, 1320, 508, 600, 500)]
    // To the left of the screen and above it.
    [InlineData(-50, -20, 600, 500, 0, 0, 600, 500)]
    // Previously the settings were higher than this screen, and "Save" could not be reached.
    [InlineData(49, 49, 1140, 1080, 49, 0, 1140, 1008)]
    [InlineData(0, 0, 5000, 5000, 0, 0, 1920, 1008)]
    public void Window_FitsOnTheScreen(
        int x, int y, int width, int height, int expectedX, int expectedY, int expectedWidth, int expectedHeight) =>
        Assert.Equal(
            new ScreenArea(expectedX, expectedY, expectedWidth, expectedHeight),
            WindowPlacement.Fit(Laptop, new ScreenArea(x, y, width, height)));

    [Fact]
    public void Window_StaysOnAMonitorToTheLeft() => Assert.Equal(
        new ScreenArea(-900, -100, 800, 600),
        WindowPlacement.Fit(new ScreenArea(-1000, -300, 900, 800), new ScreenArea(-900, 0, 800, 600)));
}
