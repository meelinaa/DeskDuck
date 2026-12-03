using DeskDuck.Core.Common;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class NotificationCenterTests : IDisposable
{
    private static readonly TimeSpan DisplayTime = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeDoNotDisturb _doNotDisturb = new();
    private readonly NotificationHistory _history;
    private readonly TestOptionsMonitor<NotificationOptions> _monitor = new(new NotificationOptions
    {
        DisplaySeconds = 10,
        Rules =
        [
            new SenderRule { Source = "Boss", Mode = SenderMode.Important },
            new SenderRule { Source = "Spam", Mode = SenderMode.Muted },
            new SenderRule { Source = "Slow", DisplaySeconds = 60 },
        ],
    });

    private readonly LiveOptions<NotificationOptions> _options;
    private readonly NotificationCenter _center;

    public NotificationCenterTests()
    {
        _history = new NotificationHistory(new MemoryStore<NotificationHistoryDocument>(), _time);
        _options = _monitor.ToLiveOptions();
        _center = new NotificationCenter(_options, _doNotDisturb, _history, _time);
    }

    private string? Visible => _center.Snapshot.Current?.DisplayText;

    public void Dispose()
    {
        _center.Dispose();
        _options.Dispose();
    }

    // Previously even a battery warning needed RabbitMQ. This only needs the app itself.
    [Fact]
    public void Post_ShowsTheNotificationImmediately()
    {
        Post("Hello");

        Assert.Equal("Hello", Visible);
        Assert.Equal(0, _center.Snapshot.WaitingCount);
    }

    [Fact]
    public void Notifications_AreShownOneAfterTheOther()
    {
        Post("One");
        Post("Two");
        Post("Three");
        Assert.Equal("One", Visible);
        Assert.Equal(2, _center.Snapshot.WaitingCount);

        _time.Advance(DisplayTime);
        Assert.Equal("Two", Visible);

        _time.Advance(DisplayTime);
        Assert.Equal("Three", Visible);

        _time.Advance(DisplayTime);
        Assert.Null(Visible);
    }

    [Fact]
    public void Dismiss_ShowsTheNextOneForItsWholeTime()
    {
        Post("One");
        Post("Two");
        _time.Advance(DisplayTime - TimeSpan.FromSeconds(1));

        _center.Dismiss();
        Assert.Equal("Two", Visible);

        // The timer of the first one must not close the second one.
        _time.Advance(DisplayTime - TimeSpan.FromSeconds(1));
        Assert.Equal("Two", Visible);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(Visible);
    }

    [Fact]
    public void Dismiss_WithoutANotification_DoesNothing()
    {
        _center.Dismiss();
        _center.DismissAll();

        Assert.Null(Visible);
        Assert.Empty(_history.Records);
    }

    [Fact]
    public void RuleWithADisplayTime_ReplacesTheGeneralOne()
    {
        Post("Long", "slow");

        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal("Long", Visible);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(Visible);
    }

    [Fact]
    public void ChangedOptions_ApplyToTheNextNotification()
    {
        _monitor.Reload(new NotificationOptions { DisplaySeconds = 3 });
        Post("Short", "Spam");

        Assert.Equal("Short", Visible);
        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.Null(Visible);
    }

    [Fact]
    public void ImportantNotifications_ComeFirstInTheirOwnOrder()
    {
        Post("Visible");
        Post("Normal");
        Post("Rule", "BOSS");
        _center.Post(Create("Flag"), isImportant: true);

        Assert.Equal(["Visible", "Rule", "Flag", "Normal"], ShowAll());
    }

    [Fact]
    public async Task MutedSender_OnlyGetsIntoTheHistory()
    {
        Assert.Equal(NotificationResult.Hidden, await ShowAsync("Buy now", " spam ").WaitAsync(Wait.Timeout));

        Assert.Null(Visible);
        NotificationRecord record = Assert.Single(_history.Records);
        Assert.Equal("Buy now", record.Message.DisplayText);
        Assert.Equal(NotificationOutcome.Muted, record.Outcome);
    }

    [Fact]
    public async Task DuringDoNotDisturb_NotificationsAreHeldBack()
    {
        _doNotDisturb.Set(new DoNotDisturbByUser(null));

        Assert.Equal(NotificationResult.Hidden, await ShowAsync("Later").WaitAsync(Wait.Timeout));

        Assert.Null(Visible);
        Assert.Equal(NotificationOutcome.Missed, Assert.Single(_history.Records).Outcome);
    }

    [Fact]
    public void DuringDoNotDisturb_ImportantNotificationsAreShown()
    {
        _doNotDisturb.Set(new DoNotDisturbByUser(null));

        Post("Rule", "Boss");
        _center.Post(Create("Flag", "Focus"), isImportant: true);

        Assert.Equal(["Rule", "Flag"], ShowAll());
    }

    // Only the app marks its own messages as important. Previously muting such a sender, for
    // example the focus timer, had no effect.
    [Fact]
    public void MutedSender_StaysMutedAlsoForImportantMessages()
    {
        _center.Post(Create("Flag", "Spam"), isImportant: true);

        Assert.Null(Visible);
        Assert.Equal(NotificationOutcome.Muted, Assert.Single(_history.Records).Outcome);
    }

    // Previously only the moment of arrival counted, and waiting notifications still appeared.
    [Fact]
    public async Task DoNotDisturbThatStartsLater_AlsoHoldsBackWaitingNotifications()
    {
        Post("Visible");
        Task<NotificationResult> waiting = ShowAsync("Waiting");
        Post("Important", "Boss");

        _doNotDisturb.Set(new DoNotDisturbByUser(null));
        _center.Dismiss();

        Assert.Equal(["Important"], ShowAll());
        Assert.Equal(NotificationResult.Hidden, await waiting.WaitAsync(Wait.Timeout));
        Assert.Contains(_history.Records, record => record.Message.DisplayText == "Waiting" && record.Outcome == NotificationOutcome.Missed);

        _doNotDisturb.Set(new DoNotDisturbOff());
        Assert.Equal([Strings.MissedNotifications(1)], ShowAll());
    }

    // A rule written by hand can contain spaces. Previously it never matched.
    [Fact]
    public void RuleWithSpaces_StillMatches()
    {
        _monitor.Reload(new NotificationOptions { Rules = [new SenderRule { Source = " CI ", Mode = SenderMode.Muted }] });

        Post("Build", "CI");

        Assert.Null(Visible);
    }

    // A request that is already canceled never appears and leaves nothing behind.
    [Fact]
    public async Task CancelledBeforeItIsShown_IsNotShown()
    {
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        Task<NotificationResult> result = _center.ShowAsync(Create("Late"), cancellation.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => result);
        Assert.Null(Visible);
        Assert.Equal(0, _center.Snapshot.WaitingCount);
    }

    // Only the sender's settings decide. Otherwise, every program could ignore "do not disturb".
    [Fact]
    public void DuringDoNotDisturb_TheSeverityDoesNotMatter()
    {
        _doNotDisturb.Set(new DoNotDisturbByUser(null));

        _center.Post(Create("Broken") with { Severity = NotificationSeverity.Error });

        Assert.Null(Visible);
    }

    [Fact]
    public void AfterDoNotDisturb_OneNotificationTellsHowManyWereMissed()
    {
        _doNotDisturb.Set(new DoNotDisturbByUser(null));
        Post("One");
        Post("Two");
        Post("Muted", "Spam");

        // Another reason is still "do not disturb".
        _doNotDisturb.Set(new DoNotDisturbByFocus());
        Assert.Null(Visible);

        _doNotDisturb.Set(new DoNotDisturbOff());
        Assert.StartsWith("Während „Nicht stören“ verpasst: 2.", Visible, StringComparison.Ordinal);
        _center.Dismiss();

        _doNotDisturb.Set(new DoNotDisturbByUser(null));
        _doNotDisturb.Set(new DoNotDisturbOff());
        Assert.Null(Visible);
    }

    [Fact]
    public async Task DismissAll_ClosesEverythingAndKeepsItInTheHistory()
    {
        Task<NotificationResult> visible = ShowAsync("One");
        Task<NotificationResult> waiting = ShowAsync("Two");

        _center.DismissAll();

        Assert.Equal(NotificationResult.AllDismissed, await visible.WaitAsync(Wait.Timeout));
        Assert.Equal(NotificationResult.AllDismissed, await waiting.WaitAsync(Wait.Timeout));
        Assert.Equal(new NotificationSnapshot(null, 0), _center.Snapshot);
        Assert.Equal(
            [("Two", NotificationOutcome.Missed), ("One", NotificationOutcome.Shown)],
            _history.Records.Select(record => (record.Message.DisplayText, record.Outcome)));

        Post("Three");
        Assert.Equal("Three", Visible);
    }

    [Fact]
    public void Skip_OnlyWritesToTheHistory()
    {
        _center.Skip(Create("Old"));

        Assert.Null(Visible);
        Assert.Equal(NotificationOutcome.Missed, Assert.Single(_history.Records).Outcome);
    }

    [Fact]
    public async Task ShowAsync_EndsWhenTheNotificationWasSeen()
    {
        Task<NotificationResult> showing = ShowAsync("Hello");
        Assert.False(showing.IsCompleted);

        _time.Advance(DisplayTime);

        Assert.Equal(NotificationResult.Shown, await showing.WaitAsync(Wait.Timeout));
    }

    // The broker delivers a message again if it was not acknowledged. It must not be shown twice.
    [Fact]
    public async Task CancelingAVisibleNotification_CountsAsShown()
    {
        using CancellationTokenSource cancellation = new();
        Task<NotificationResult> showing = _center.ShowAsync(Create("Hello"), cancellation.Token);

        await cancellation.CancelAsync();

        Assert.Equal(NotificationResult.Shown, await showing.WaitAsync(Wait.Timeout));
        Assert.Equal("Hello", Visible);

        _time.Advance(DisplayTime);
        Assert.Null(Visible);
    }

    [Fact]
    public async Task CancelingAWaitingNotification_RemovesIt()
    {
        using CancellationTokenSource cancellation = new();
        Post("Visible");
        Task<NotificationResult> waiting = _center.ShowAsync(Create("Waiting"), cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(Wait.Timeout));
        Assert.Equal(["Visible"], ShowAll());
        Assert.Single(_history.Records);
    }

    [Fact]
    public async Task WithACanceledToken_NothingIsShown()
    {
        Task<NotificationResult> showing = _center.ShowAsync(Create("Hello"), new CancellationToken(canceled: true));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showing);
        Assert.Null(Visible);
    }

    [Fact]
    public async Task Dispose_EndsAllNotifications()
    {
        Task<NotificationResult> visible = ShowAsync("Visible");
        Task<NotificationResult> waiting = ShowAsync("Waiting");

        _center.Dispose();

        Assert.Equal(NotificationResult.Shown, await visible.WaitAsync(Wait.Timeout));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(Wait.Timeout));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ShowAsync("Too late"));
        Assert.Null(Visible);
    }

    [Fact]
    public void Changed_IsRaisedForEveryVisibleChange()
    {
        List<NotificationSnapshot> states = [];
        _center.Changed += () => states.Add(_center.Snapshot);

        Post("One");
        Post("Two");
        _center.Dismiss();
        _center.DismissAll();

        Assert.Equal(
            [("One", 0), ("One", 1), ("Two", 0), (null, 0)],
            states.Select(state => (state.Current?.DisplayText, state.WaitingCount)));
    }

    // Subscribers may call back. With a lock that is still held, this could block the app.
    [Fact]
    public void Subscribers_CanUseTheCenter()
    {
        _center.Changed += () =>
        {
            if (Visible == "One")
                Task.Run(_center.Dismiss).Wait(Wait.Timeout);
        };

        Post("One");

        Assert.Null(Visible);
    }

    private static NotificationMessage Create(string text, string source = "Test") =>
        new() { Source = source, Text = text };

    private void Post(string text, string source = "Test") => _center.Post(Create(text, source));

    private Task<NotificationResult> ShowAsync(string text, string source = "Test") =>
        _center.ShowAsync(Create(text, source), CancellationToken.None);

    /// <summary>Closes all notifications one by one and returns their texts.</summary>
    private List<string> ShowAll()
    {
        List<string> texts = [];
        while (Visible is { } text)
        {
            texts.Add(text);
            _center.Dismiss();
        }

        return texts;
    }
}
