using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class AppMessagesTests
{
    [Fact]
    public void MessageOfAnotherProgram_StaysTheSame()
    {
        NotificationMessage message = new()
        {
            Id = "build-1",
            Source = "CI",
            Title = "Build",
            Text = "Done",
            Link = "https://example.com/build/1",
        };

        Assert.Equal(message, AppMessages.FromOtherProgram(message));
    }

    // Previously another program could look like a warning of the app.
    [Theory]
    [InlineData(AppMessages.AppSource)]
    [InlineData("deskduck")]
    [InlineData(" DeskDuck ")]
    [InlineData(FocusTimer.Source)]
    public void NameOfTheApp_IsMarkedAsExternal(string source)
    {
        NotificationMessage message = AppMessages.FromOtherProgram(new NotificationMessage { Source = source, Text = "x" });

        Assert.Equal($"{source.Trim()} (external)", message.Source);
    }

    [Fact]
    public void MarkedName_DoesNotMatchTheRuleOfTheApp()
    {
        NotificationOptions options = new()
        {
            Rules = [new SenderRule { Source = AppMessages.AppSource, Mode = SenderMode.Important }],
        };

        NotificationMessage message = AppMessages.FromOtherProgram(
            new NotificationMessage { Source = AppMessages.AppSource, Text = "x" });

        Assert.Null(options.FindRule(message.Source));
    }

    // Previously any program could send megabytes, and the history kept 200 of them.
    [Fact]
    public void LongParts_AreShortened()
    {
        string name = new('n', AppMessages.MaxNameLength + 1);
        string text = new('t', AppMessages.MaxTextLength + 1);

        NotificationMessage message = AppMessages.FromOtherProgram(new NotificationMessage
        {
            Id = name,
            Source = name,
            Title = name,
            Text = text,
            Message = text,
        });

        Assert.All(
            [message.Id, message.Source, message.Title],
            part => Assert.Equal(AppMessages.MaxNameLength + 2, part!.Length));
        Assert.All(
            [message.Text, message.Message],
            part => Assert.Equal(AppMessages.MaxTextLength + 2, part!.Length));
    }

    // A shortened link leads somewhere else.
    [Fact]
    public void LongLink_IsDropped()
    {
        string link = "https://example.com/" + new string('a', AppMessages.MaxLinkLength);

        NotificationMessage message = AppMessages.FromOtherProgram(new NotificationMessage { Text = "x", Link = link });

        Assert.Null(message.Link);
        Assert.Equal("x", message.Text);
    }
}
