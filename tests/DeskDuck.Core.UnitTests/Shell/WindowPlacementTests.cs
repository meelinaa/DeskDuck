using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Shell;

namespace DeskDuck.Core.UnitTests.Shell;

public sealed class WindowPlacementTests
{
    // A display with 1920 × 1080 pixels, a scaling of 150 % and the taskbar at the bottom.
    private static readonly ScreenArea Laptop = new(0, 0, 1920, 1008);

    [Theory]
    [InlineData(600, 500, 660, 254, 600, 500)]
    // An odd difference is rounded down.
    [InlineData(601, 501, 659, 253, 601, 501)]
    // Previously the settings were higher than this screen, and "Save" could not be reached.
    [InlineData(1140, 1080, 390, 0, 1140, 1008)]
    [InlineData(5000, 5000, 0, 0, 1920, 1008)]
    public void Window_IsInTheMiddleAndFits(
        int width, int height, int expectedX, int expectedY, int expectedWidth, int expectedHeight) =>
        Assert.Equal(
            new ScreenArea(expectedX, expectedY, expectedWidth, expectedHeight),
            WindowPlacement.Center(Laptop, width, height));

    // The taskbar on the left: the usable part does not start at 0.
    [Fact]
    public void Window_IsInTheMiddleOfTheUsablePart() => Assert.Equal(
        new ScreenArea(380, 254, 1200, 500),
        WindowPlacement.Center(new ScreenArea(80, 0, 1800, 1008), 1200, 500));

    [Fact]
    public void Window_StaysOnAMonitorToTheLeft() => Assert.Equal(
        new ScreenArea(-950, -200, 800, 600),
        WindowPlacement.Center(new ScreenArea(-1000, -300, 900, 800), 800, 600));
}
