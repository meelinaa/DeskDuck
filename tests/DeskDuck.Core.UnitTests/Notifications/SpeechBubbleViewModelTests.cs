using System.Globalization;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.TestSupport;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class SpeechBubbleViewModelTests : IDisposable
{
    private readonly FakeNotificationCenter _notifications = new();
    private readonly SpeechBubbleViewModel _viewModel;

    public SpeechBubbleViewModelTests() => _viewModel = new SpeechBubbleViewModel(_notifications);

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public void WithoutANotification_NothingIsVisible()
    {
        Assert.False(_viewModel.IsVisible);
        Assert.False(_viewModel.HasLink);
        Assert.Empty(_viewModel.LinkText);
    }

    [Fact]
    public void Notification_IsShownWithAllItsParts()
    {
        _notifications.Show(new NotificationMessage
        {
            Title = "Build",
            Text = "Finished",
            Severity = NotificationSeverity.Success,
            Link = "https://example.com/builds/42",
        });

        Assert.True(_viewModel.IsVisible);
        Assert.Equal("Build", _viewModel.Title);
        Assert.Equal("Finished", _viewModel.Text);
        Assert.Equal("#006400", _viewModel.ColorHex);
        Assert.Equal("https://example.com/builds/42", _viewModel.Link?.AbsoluteUri);
        Assert.Equal("example.com öffnen", _viewModel.LinkText);
        Assert.Equal("Alle schließen", _viewModel.CloseAllText);
    }

    // The window is already closing, so its content must not change anymore.
    [Fact]
    public void AfterTheLastNotification_OnlyTheVisibilityChanges()
    {
        _notifications.Show(new NotificationMessage { Title = "Build", Text = "Finished" });

        _notifications.Show(null);

        Assert.False(_viewModel.IsVisible);
        Assert.Equal("Build", _viewModel.Title);
    }

    [Fact]
    public void CloseAll_TellsHowManyThereAre()
    {
        _notifications.Show(new NotificationMessage { Text = "One" }, waitingCount: 2);
        Assert.Equal("Alle schließen (3)", _viewModel.CloseAllText);

        _viewModel.DismissCommand.Execute(null);
        _viewModel.DismissAllCommand.Execute(null);

        Assert.Equal(1, _notifications.DismissCount);
        Assert.Equal(1, _notifications.DismissAllCount);
    }

    // The first letter is Cyrillic, although it looks like an "a".
    [Fact]
    public void AddressThatLooksLikeAnotherOne_IsShownInItsTechnicalForm()
    {
        _notifications.Show(new NotificationMessage { Text = "Login", Link = "https://аpple.com" });

        Assert.Equal("xn--pple-43d.com öffnen", _viewModel.LinkText);
    }

    [Fact]
    public void AfterDispose_ChangesAreIgnored()
    {
        _viewModel.Dispose();

        _notifications.Show(new NotificationMessage { Text = "Too late" });

        Assert.False(_viewModel.IsVisible);
    }

    // WCAG 2.2 requires a contrast of at least 4.5:1 for texts of this size.
    [Theory]
    [InlineData(NotificationSeverity.None)]
    [InlineData(NotificationSeverity.Info)]
    [InlineData(NotificationSeverity.Success)]
    [InlineData(NotificationSeverity.Warning)]
    [InlineData(NotificationSeverity.Error)]
    [InlineData((NotificationSeverity)99)]
    public void TitleColors_AreReadableOnWhite(NotificationSeverity severity)
    {
        int rgb = int.Parse(
            SeverityColors.Get(severity).AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        double luminance = (0.2126 * ToLinear(rgb >> 16)) + (0.7152 * ToLinear(rgb >> 8)) + (0.0722 * ToLinear(rgb));

        Assert.True(1.05 / (luminance + 0.05) >= 4.5);
    }

    private static double ToLinear(int value)
    {
        double channel = (value & 0xFF) / 255.0;
        return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
}
