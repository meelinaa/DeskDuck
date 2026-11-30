using System.ComponentModel.DataAnnotations;
using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class NotificationOptionsTests
{
    private static readonly SenderRule Rule = new() { Source = "Build", Mode = SenderMode.Important };

    [Theory]
    [InlineData("Build", true)]
    [InlineData(" build ", true)]
    [InlineData("Build 2", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void FindRule_IgnoresCaseAndSpaces(string? source, bool isFound) =>
        Assert.Equal(isFound, new NotificationOptions { Rules = [Rule] }.FindRule(source) is not null);

    // Every reload creates new lists. With the usual comparison, each one would look like a change.
    [Fact]
    public void Options_WithTheSameContent_AreEqual()
    {
        NotificationOptions first = new() { Rules = [Rule] };
        NotificationOptions second = new() { Rules = [Rule with { }] };

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(first, new NotificationOptions { Rules = [Rule with { Mode = SenderMode.Muted }] });
        Assert.NotEqual(first, new NotificationOptions { Rules = [Rule], DisplaySeconds = 5 });
        Assert.NotEqual(first, new NotificationOptions());
        Assert.False(first.Equals(null));
    }

    [Theory]
    [InlineData(30, null, true)]
    [InlineData(3, 600, true)]
    [InlineData(2, null, false)]
    [InlineData(601, null, false)]
    [InlineData(30, 2, false)]
    [InlineData(30, 601, false)]
    public void DisplayTimes_AreChecked(int general, int? ofRule, bool isValid)
    {
        NotificationOptions options = new()
        {
            DisplaySeconds = general,
            Rules = [Rule with { DisplaySeconds = ofRule }],
        };

        Assert.Equal(
            isValid,
            Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true));
    }
}
