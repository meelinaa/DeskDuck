using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;
using DeskDuck.TestSupport;
using Moq;

namespace DeskDuck.Core.UnitTests.LocalCommands;

public sealed class LocalRequestHandlerTests
{
    private readonly FakeNotificationCenter _notifications = new();
    private readonly FakeDoNotDisturb _doNotDisturb = new();
    private readonly Mock<IAppShell> _shell = new();
    private readonly LocalRequestHandler _handler;

    public LocalRequestHandlerTests() =>
        _handler = new LocalRequestHandler(_notifications, _doNotDisturb, _shell.Object);

    // Other programs must not be able to ignore "do not disturb". Only the user can allow that.
    [Fact]
    public void Notify_ShowsTheNotificationAsANormalOne()
    {
        NotificationMessage message = new() { Text = "Done" };

        Assert.Equal(new LocalResponse(), _handler.Handle(new NotifyRequest(message)));

        Assert.Equal([message], _notifications.Posted);
        Assert.Empty(_notifications.Important);
    }

    // Otherwise the command line could look like a warning of the app.
    [Fact]
    public void Notify_WithTheNameOfTheApp_IsMarkedAsExternal()
    {
        _handler.Handle(new NotifyRequest(new NotificationMessage { Source = AppMessages.AppSource, Text = "x" }));

        Assert.Equal("DeskDuck (external)", Assert.Single(_notifications.Posted).Source);
    }

    [Fact]
    public void Notify_WithALongText_IsShortened()
    {
        NotificationMessage message = new() { Text = new string('x', AppMessages.MaxTextLength * 2) };

        _handler.Handle(new NotifyRequest(message));

        Assert.Equal(AppMessages.MaxTextLength + 2, Assert.Single(_notifications.Posted).Text!.Length);
    }

    [Fact]
    public void Notify_WithoutContent_IsRejected()
    {
        // JSON can contain null even where the type does not allow it.
        Assert.NotNull(_handler.Handle(new NotifyRequest(null!)).Error);
        Assert.NotNull(_handler.Handle(new NotifyRequest(new NotificationMessage { Source = "CI" })).Error);

        Assert.Empty(_notifications.Posted);
    }

    [Fact]
    public void Open_OpensTheWindow()
    {
        Assert.Null(_handler.Handle(new OpenWindowRequest(WindowKind.Timers)).Error);

        _shell.Verify(shell => shell.Open(WindowKind.Timers), Times.Once);
    }

    // Previously a number without a window ended the whole application.
    [Theory]
    [InlineData(99)]
    [InlineData(-1)]
    public void Open_WithAnUnknownWindow_IsRejected(int window)
    {
        Assert.NotNull(_handler.Handle(new OpenWindowRequest((WindowKind)window)).Error);

        _shell.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true, null, "on")]
    [InlineData(true, 1, "on 00:01:00")]
    [InlineData(true, 1440, "on 1.00:00:00")]
    [InlineData(false, null, "off")]
    public void DoNotDisturb_IsTurnedOnOrOff(bool isOn, int? minutes, string expected)
    {
        Assert.Null(_handler.Handle(new DoNotDisturbRequest(isOn, minutes)).Error);

        Assert.Equal([expected], _doNotDisturb.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1441)]
    [InlineData(int.MaxValue)]
    public void DoNotDisturb_WithAnInvalidTime_IsRejected(int minutes)
    {
        Assert.NotNull(_handler.Handle(new DoNotDisturbRequest(true, minutes)).Error);

        Assert.Empty(_doNotDisturb.Calls);
    }

    [Fact]
    public void BringBack_MovesTheCharacter()
    {
        Assert.Null(_handler.Handle(new BringBackRequest()).Error);

        _shell.Verify(shell => shell.BringBackCharacter(), Times.Once);
    }

    [Fact]
    public void Exit_EndsTheApp()
    {
        Assert.Null(_handler.Handle(new ExitRequest()).Error);

        _shell.Verify(shell => shell.Shutdown(), Times.Once);
    }
}
