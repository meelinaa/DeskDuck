using System.Collections.Concurrent;
using CommunityToolkit.Mvvm.Messaging;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace DeskDuck.Core.UnitTests.Shell;

public sealed class MainViewModelTests : IDisposable
{
    private readonly StrongReferenceMessenger _messenger = new();
    private readonly Mock<IDuckWindowManager> _windowManager = new();
    private readonly FakeTimeProvider _time = new();
    private readonly MainViewModel _viewModel;

    public MainViewModelTests()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        _viewModel = new MainViewModel(_messenger, _windowManager.Object, _time);
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public void Notification_IsShownCompletely()
    {
        Show(new NotificationMessage
        {
            Source = "Build",
            Text = "Fertig",
            Link = "https://example.com/",
            Severity = NotificationSeverity.Success,
        });

        Assert.True(_viewModel.IsNotificationVisible);
        Assert.Equal("Build", _viewModel.NotificationTitle);
        Assert.Equal("Fertig", _viewModel.NotificationText);
        Assert.Equal(new Uri("https://example.com/"), _viewModel.NotificationLink);
        Assert.True(_viewModel.HasNotificationLink);
        Assert.Equal("#006400", _viewModel.NotificationColorHex);
    }

    [Theory]
    [InlineData(NotificationSeverity.None, "#1A1A1A")]
    [InlineData(NotificationSeverity.Info, "#00008B")]
    [InlineData(NotificationSeverity.Success, "#006400")]
    [InlineData(NotificationSeverity.Warning, "#8B0000")]
    [InlineData(NotificationSeverity.Error, "#8B0000")]
    public void Severity_DecidesTheColor(NotificationSeverity severity, string expected)
    {
        Show(new NotificationMessage { Text = "Text", Severity = severity });

        Assert.Equal(expected, _viewModel.NotificationColorHex);
    }

    [Fact]
    public async Task Notification_IsHiddenAfterItsDisplayTime()
    {
        Show(new NotificationMessage { Text = "Text", Link = "https://example.com/" });

        _time.Advance(NotificationDisplay.Duration - TimeSpan.FromSeconds(1));
        Assert.True(_viewModel.IsNotificationVisible);

        _time.Advance(TimeSpan.FromSeconds(1));
        await Wait.UntilAsync(() => _viewModel.NotificationLink is null, "the notification was hidden");
        Assert.False(_viewModel.IsNotificationVisible);
        Assert.Empty(_viewModel.NotificationText);
    }

    [Fact]
    public async Task NewNotification_GetsItsFullDisplayTime()
    {
        Show(new NotificationMessage { Text = "Erste" });
        _time.Advance(TimeSpan.FromSeconds(20));

        Show(new NotificationMessage { Text = "Zweite" });
        _time.Advance(TimeSpan.FromSeconds(20));
        await Task.Delay(50);

        Assert.True(_viewModel.IsNotificationVisible);
        Assert.Equal("Zweite", _viewModel.NotificationText);
    }

    [Fact]
    public async Task PersistentNotification_StaysVisible()
    {
        Show(new NotificationMessage { Text = "Offline" }, isPersistent: true);

        _time.Advance(TimeSpan.FromHours(1));
        await Task.Delay(50);

        Assert.True(_viewModel.IsNotificationVisible);
    }

    // Previously the warning about a missing broker could not be closed.
    [Fact]
    public void Dismiss_HidesEvenAPersistentNotification()
    {
        Show(new NotificationMessage { Text = "Offline" }, isPersistent: true);

        _viewModel.DismissNotificationCommand.Execute(null);

        Assert.False(_viewModel.IsNotificationVisible);
    }

    // Previously the next message still had to wait for the rest of the 30 seconds.
    [Fact]
    public void Dismiss_IsReportedForTheVisibleNotificationOnly()
    {
        ShowNotificationMessage replaced = new(new NotificationMessage { Text = "Erste" });
        ShowNotificationMessage visible = new(new NotificationMessage { Text = "Zweite" });
        _messenger.Send(replaced);
        _messenger.Send(visible);

        _viewModel.DismissNotificationCommand.Execute(null);

        Assert.True(visible.Dismissed.IsCompletedSuccessfully);
        Assert.False(replaced.Dismissed.IsCompleted);
    }

    [Theory]
    [InlineData(DuckState.WalkingLeft, "duck-walking-to-left.gif")]
    [InlineData(DuckState.WalkingRight, "duck-walking-to-right.gif")]
    [InlineData(DuckState.Held, "pokeball.gif")]
    [InlineData(DuckState.Waiting, "duck-sitting.gif")]
    [InlineData(DuckState.Stopped, "duck-sitting.gif")]
    public void State_DecidesThePicture(DuckState state, string expectedFile)
    {
        _viewModel.OnDuckStateChanged(state);

        Assert.EndsWith(expectedFile, _viewModel.DuckImageUri, StringComparison.Ordinal);
    }

    [Fact]
    public void Position_IsShownAsText()
    {
        _viewModel.OnDuckPositionChanged(-12, 345);

        Assert.Equal("X: -12, Y: 345", _viewModel.CoordinatesText);
    }

    [Fact]
    public void Commands_AreForwardedToTheWindowManager()
    {
        _viewModel.OpenChatCommand.Execute(null);
        _viewModel.OpenSettingsCommand.Execute(null);
        _viewModel.ExitCommand.Execute(null);

        _windowManager.Verify(m => m.OpenChatWindow(), Times.Once);
        _windowManager.Verify(m => m.OpenSettingsWindow(), Times.Once);
        _windowManager.Verify(m => m.Shutdown(), Times.Once);
    }

    [Fact]
    public void Notification_FromABackgroundThread_IsPassedToTheUserInterfaceThread()
    {
        RecordingContext uiContext = new();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        using MainViewModel viewModel = new(_messenger, _windowManager.Object, _time);
        SynchronizationContext.SetSynchronizationContext(null);

        Show(new NotificationMessage { Text = "Text" });
        Assert.False(viewModel.IsNotificationVisible);

        uiContext.RunAll();
        Assert.True(viewModel.IsNotificationVisible);
    }

    // Previously the old timer could hide the new notification right away. This happened when the
    // timer ended while the new notification was already waiting for the user interface thread.
    [Fact]
    public async Task NotificationThatWaitsWhileTheOldTimerEnds_StaysVisible()
    {
        RecordingContext uiContext = new();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        using MainViewModel viewModel = new(_messenger, _windowManager.Object, _time);
        SynchronizationContext.SetSynchronizationContext(null);
        Show(new NotificationMessage { Text = "Alt" });
        uiContext.RunAll();

        Show(new NotificationMessage { Text = "Neu" });
        _time.Advance(NotificationDisplay.Duration);
        await Wait.UntilAsync(() => uiContext.Count == 2, "the old timer ended");
        uiContext.RunAll();

        Assert.True(viewModel.IsNotificationVisible);
        Assert.Equal("Neu", viewModel.NotificationText);
    }

    [Fact]
    public void Dispose_StopsReceivingNotifications()
    {
        _viewModel.Dispose();

        Show(new NotificationMessage { Text = "Text" });

        Assert.False(_viewModel.IsNotificationVisible);
    }

    private void Show(NotificationMessage message, bool isPersistent = false) =>
        _messenger.Send(new ShowNotificationMessage(message, isPersistent));

    /// <summary>Collects the work for the user interface thread until the test runs it.</summary>
    private sealed class RecordingContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<Action> _work = new();

        public int Count => _work.Count;

        public override void Post(SendOrPostCallback d, object? state) => _work.Enqueue(() => d(state));

        public void RunAll()
        {
            SynchronizationContext? previous = Current;
            SetSynchronizationContext(this);
            try
            {
                while (_work.TryDequeue(out Action? action))
                    action();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }
    }
}
