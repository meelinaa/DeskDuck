using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Shell;
using DeskDuck.TestSupport;
using Moq;

namespace DeskDuck.Core.UnitTests.Shell;

public sealed class AppMenuTests
{
    private readonly Mock<IAppShell> _shell = new();
    private readonly Mock<IDuckMovementController> _movement = new();
    private readonly FakeDoNotDisturb _doNotDisturb = new();
    private readonly AppMenu _menu;

    public AppMenuTests()
    {
        _movement.SetupProperty(movement => movement.IsStandingStill);
        _menu = new AppMenu(_shell.Object, _doNotDisturb, _movement.Object);
    }

    [Theory]
    [InlineData("Chat mit KI", WindowKind.Chat)]
    [InlineData("Meldungen", WindowKind.Notifications)]
    [InlineData("Fokus und Erinnerungen", WindowKind.Timers)]
    [InlineData("Einstellungen", WindowKind.Settings)]
    public void EveryWindow_CanBeOpened(string text, WindowKind window)
    {
        Find(text).Execute();

        _shell.Verify(shell => shell.Open(window), Times.Once);
        _shell.VerifyNoOtherCalls();
    }

    [Fact]
    public void EveryWindow_HasAnEntry()
    {
        foreach (MenuCommand command in _menu.Build().OfType<MenuCommand>())
            command.Execute();

        foreach (WindowKind window in Enum.GetValues<WindowKind>())
            _shell.Verify(shell => shell.Open(window), Times.Once);

        _shell.Verify(shell => shell.BringBackCharacter(), Times.Once);
        _shell.Verify(shell => shell.Shutdown(), Times.Once);
    }

    [Fact]
    public void DoNotDisturb_ShowsAndChangesTheState()
    {
        Assert.False(Find("Nicht stören").IsChecked);

        Find("Nicht stören").Execute();
        Assert.True(Find("Nicht stören").IsChecked);

        Find("Nicht stören").Execute();
        Assert.Equal(["on", "off"], _doNotDisturb.Calls);
    }

    [Fact]
    public void DoNotDisturb_CanBeTurnedOnForSomeTime()
    {
        MenuGroup group = Assert.Single(_menu.Build().OfType<MenuGroup>());

        foreach (MenuCommand command in group.Entries.Cast<MenuCommand>())
            command.Execute();

        Assert.Equal(["on 00:30:00", "on 01:00:00", "on 02:00:00", "on 08:00:00"], _doNotDisturb.Calls);
        Assert.IsType<DoNotDisturbByUser>(_doNotDisturb.State);
    }

    [Fact]
    public void StandStill_ShowsAndChangesTheState()
    {
        MenuCommand command = _menu.Build().OfType<MenuCommand>().Single(item => item.Text == "Stehen bleiben");
        Assert.False(command.IsChecked);

        command.Execute();

        Assert.True(Find("Stehen bleiben").IsChecked);
        Find("Stehen bleiben").Execute();
        Assert.False(Find("Stehen bleiben").IsChecked);
    }

    private MenuCommand Find(string text) =>
        Assert.Single(_menu.Build().OfType<MenuCommand>(), command => command.Text == text);
}
