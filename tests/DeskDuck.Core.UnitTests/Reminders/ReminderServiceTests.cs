using System.Collections.Concurrent;
using DeskDuck.Core.Features.Reminders;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Reminders;

public sealed class ReminderServiceTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = TestTime.At("2026-11-30 09:00");

    private readonly FakeTimeProvider _time = TestTime.CreateClock("2026-11-30 09:00");
    private readonly FakeNotificationCenter _notifications = new();
    private readonly MemoryStore<ReminderDocument> _store = new();
    private readonly ReminderService _service;

    public ReminderServiceTests()
    {
        _service = Create();
    }

    public async ValueTask DisposeAsync()
    {
        await _service.StopAsync(CancellationToken.None);
        _service.Dispose();
    }

    // A file edited by hand. Previously an empty reminder stopped the app at every start.
    [Fact]
    public void EmptyRemindersInTheFile_AreSkipped()
    {
        Reminder reminder = new(Guid.NewGuid(), "Wasser", Start.AddHours(1), ReminderRepeat.Once);
        _store.Document = new ReminderDocument { Reminders = [null!, reminder] };

        using ReminderService restarted = Create();

        Assert.Equal([reminder], restarted.Items);
    }

    [Fact]
    public void Items_AreSortedAndSurviveARestart()
    {
        int changes = 0;
        _service.Changed += () => changes++;
        _service.Add("Second", Start.AddMinutes(20), ReminderRepeat.Daily);
        _service.Add("First", Start.AddMinutes(10), ReminderRepeat.Once);

        using ReminderService restarted = Create();

        Assert.Equal(["First", "Second"], restarted.Items.Select(item => item.Text));
        Assert.Equal(_service.Items, restarted.Items);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Remove_DeletesOnlyThisReminder()
    {
        _service.Add("Keep", Start.AddMinutes(1), ReminderRepeat.Once);
        _service.Add("Delete", Start.AddMinutes(2), ReminderRepeat.Once);

        _service.Remove(_service.Items[1].Id);

        Assert.Equal("Keep", Assert.Single(_store.Document.Reminders).Text);
    }

    [Fact]
    public void ReminderThatIsDue_IsShownOnceAndAsImportant()
    {
        _service.Add("Tea", Start.AddMinutes(1), ReminderRepeat.Once);

        _service.ShowDue();
        Assert.Empty(_notifications.Posted);

        _time.Advance(TimeSpan.FromMinutes(1));
        _service.ShowDue();
        _service.ShowDue();

        Assert.Equal("Tea", Assert.Single(_notifications.Important).Text);
        Assert.Equal("Reminder", _notifications.Posted[0].Source);
        Assert.Equal("Erinnerung", _notifications.Posted[0].Title);
        Assert.Empty(_service.Items);
        Assert.Empty(_store.Document.Reminders);
    }

    [Fact]
    public void RepeatedReminder_StaysInTheList()
    {
        _service.Add("Water", Start.AddMinutes(1), ReminderRepeat.Daily);

        _time.Advance(TimeSpan.FromMinutes(1));
        _service.ShowDue();

        Assert.Equal(["Water"], _notifications.Texts);
        Assert.Equal(TestTime.At("2026-12-01 09:01"), Assert.Single(_service.Items).DueAt);
    }

    // Previously it came at 4:00 in New York and the list still showed 10:00.
    [Fact]
    public void DailyReminder_AfterAJourney_ComesAtItsLocalTime()
    {
        _service.Add("Water", TestTime.At("2026-11-30 10:00"), ReminderRepeat.Daily);
        _time.SetLocalTimeZone(TestTime.NewYork);

        _time.Advance(TimeSpan.FromHours(1));
        _service.ShowDue();
        Assert.Empty(_notifications.Posted);
        Assert.Equal("2026-11-30 10:00 -05:00", TestTime.Show(Assert.Single(_service.Items).DueAt));
        Assert.Equal("2026-11-30 10:00 -05:00", TestTime.Show(Assert.Single(_store.Document.Reminders).DueAt));

        _time.Advance(TimeSpan.FromHours(6));
        _service.ShowDue();
        Assert.Equal(["Water"], _notifications.Texts);
        Assert.Equal("2026-12-01 10:00 -05:00", TestTime.Show(Assert.Single(_service.Items).DueAt));
    }

    [Fact]
    public void ReminderOfAnotherTimeZone_IsShownInLocalTimeAfterAStart()
    {
        DateTimeOffset newYork = new(2026, 11, 30, 3, 0, 0, TimeSpan.FromHours(-5));
        _store.Document = new ReminderDocument
        {
            Reminders = [new Reminder(Guid.NewGuid(), "Call", newYork, ReminderRepeat.Once)],
        };

        using ReminderService restarted = Create();

        Assert.Equal("2026-11-30 09:00 +01:00", TestTime.Show(Assert.Single(restarted.Items).DueAt));
    }

    // Previously "in 1440 minutes" on the day before daylight saving time started showed 10:00 but
    // came at 11:00, and then every day at 10:00.
    [Fact]
    public void ReminderInMinutes_OverTheStartOfDaylightSavingTime_ShowsWhenItComes()
    {
        FakeTimeProvider time = TestTime.CreateClock("2027-03-27 10:00");
        using ReminderService service = new(_store, _notifications, time);

        service.Add("Water", time.GetLocalNow().AddMinutes(1440), ReminderRepeat.Daily);

        Assert.Equal("2027-03-28 11:00 +02:00", TestTime.Show(Assert.Single(service.Items).DueAt));
    }

    // A crash directly after the notification must not show it again at every start.
    [Fact]
    public void Reminder_IsSavedAsDoneBeforeItIsShown()
    {
        _service.Add("Tea", Start, ReminderRepeat.Once);
        int remaining = -1;
        _service.Changed += () => remaining = _notifications.Posted.Count;

        _service.ShowDue();

        Assert.Equal(0, remaining);
        Assert.Single(_notifications.Posted);
    }

    // The app was closed or the computer was asleep. It is shown once, not once for each day.
    [Fact]
    public void ReminderThatWasMissed_IsShownOnceWithItsTime()
    {
        _service.Add("Water", Start, ReminderRepeat.Daily);
        _time.Advance(TimeSpan.FromDays(3) + TimeSpan.FromHours(1));

        using ReminderService restarted = Create();
        restarted.ShowDue();

        Assert.Equal(["Water (war fällig: 30.11.2026 09:00)"], _notifications.Texts);
        Assert.Equal(TestTime.At("2026-12-04 09:00"), Assert.Single(restarted.Items).DueAt);
    }

    [Theory]
    [InlineData(119, "Tea")]
    [InlineData(120, "Tea (war fällig: 30.11.2026 09:00)")]
    public void SmallDelay_IsNotMentioned(int seconds, string expected)
    {
        _service.Add("Tea", Start, ReminderRepeat.Once);
        _time.Advance(TimeSpan.FromSeconds(seconds));

        _service.ShowDue();

        Assert.Equal([expected], _notifications.Texts);
    }

    [Fact]
    public async Task RunningService_ShowsRemindersOnItsOwn()
    {
        await _service.StartAsync(CancellationToken.None);

        // Added while the service waits: it has to notice a reminder that is due soon.
        _service.Add("Now", Start, ReminderRepeat.Once);
        await Wait.UntilAsync(() => _notifications.Posted.Count == 1, "the new reminder was shown at once");

        _service.Add("Later", Start.AddMinutes(5), ReminderRepeat.Once);
        await Wait.UntilAsync(
            () =>
            {
                if (_notifications.Posted.Count < 2)
                    _time.Advance(TimeSpan.FromSeconds(5));

                return _notifications.Posted.Count == 2;
            },
            "the second reminder was shown");

        Assert.Equal(["Now", "Later"], _notifications.Texts);
        Assert.InRange(_time.GetUtcNow(), Start.AddMinutes(5), Start.AddMinutes(30));
    }

    // Timers stop while the computer is asleep. A single long one would be late afterwards.
    [Fact]
    public async Task RunningService_NeverWaitsLongerThanItsInterval()
    {
        ListingTimeProvider time = new(Start);
        using ReminderService service = new(_store, _notifications, time);
        service.Add("Tomorrow", Start.AddDays(1), ReminderRepeat.Once);

        await service.StartAsync(CancellationToken.None);
        await Wait.UntilAsync(() => !time.DueTimes.IsEmpty, "the service waits");
        await service.StopAsync(CancellationToken.None);

        Assert.All(time.DueTimes, due => Assert.True(due <= ReminderService.CheckInterval));
    }

    private ReminderService Create() => new(_store, _notifications, _time);

    /// <summary>Records how long the timers run.</summary>
    private sealed class ListingTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public ConcurrentQueue<TimeSpan> DueTimes { get; } = new();

        public override DateTimeOffset GetUtcNow() => now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            DueTimes.Enqueue(dueTime);
            return base.CreateTimer(callback, state, dueTime, period);
        }
    }
}
