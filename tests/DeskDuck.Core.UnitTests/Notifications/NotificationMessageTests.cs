using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class NotificationMessageTests
{
    [Theory]
    [InlineData("Title", "Source", "Title")]
    [InlineData(null, "Source", "Source")]
    [InlineData("  ", "Source", "Source")]
    [InlineData(null, null, "Notification")]
    [InlineData("", " ", "Notification")]
    public void DisplayTitle_UsesTheFirstAvailableText(string? title, string? source, string expected) =>
        Assert.Equal(expected, new NotificationMessage { Title = title, Source = source }.DisplayTitle);

    [Theory]
    [InlineData("Message", "Text", "Message")]
    [InlineData(null, "Text", "Text")]
    [InlineData("", "Text", "Text")]
    [InlineData(null, null, "")]
    public void DisplayText_UsesTheFirstAvailableText(string? message, string? text, string expected) =>
        Assert.Equal(expected, new NotificationMessage { Message = message, Text = text }.DisplayText);

    [Theory]
    [InlineData("https://example.com/page")]
    [InlineData("http://example.com/")]
    public void DisplayLink_AllowsWebAddresses(string link) =>
        Assert.Equal(new Uri(link), new NotificationMessage { Link = link }.DisplayLink);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a link")]
    [InlineData("/relative/path")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ms-settings:privacy")]
    public void DisplayLink_RejectsEverythingElse(string? link) =>
        Assert.Null(new NotificationMessage { Link = link }.DisplayLink);

    [Theory]
    [InlineData("Title", null, null, true)]
    [InlineData(null, "Text", null, true)]
    [InlineData(null, null, "Message", true)]
    [InlineData(null, null, null, false)]
    [InlineData(" ", " ", " ", false)]
    public void HasContent_NeedsATitleOrAText(string? title, string? text, string? message, bool expected)
    {
        NotificationMessage notification = new()
        {
            Source = "Source",
            Title = title,
            Text = text,
            Message = message,
        };

        Assert.Equal(expected, notification.HasContent);
    }
}
