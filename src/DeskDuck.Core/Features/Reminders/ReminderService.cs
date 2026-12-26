using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Hosting;

namespace DeskDuck.Core.Features.Reminders;

/// <summary>Manages the reminders of the user. All members are thread-safe.</summary>
public interface IReminders
{
    /// <summary>Raised when the list has changed, possibly on a background thread.</summary>
    event Action? Changed;

    /// <summary>Gets the reminders. The next one is the first.</summary>
    IReadOnlyList<Reminder> Items { get; }

    /// <summary>Adds a reminder.</summary>
    /// <param name="text">What the user wants to be reminded of.</param>
    /// <param name="dueAt">When it is due.</param>
    /// <param name="repeat">Whether it repeats.</param>
    void Add(string text, DateTimeOffset dueAt, ReminderRepeat repeat);

    /// <summary>Removes a reminder.</summary>
    /// <param name="id">The reminder.</param>
    void Remove(Guid id);
}

/// <summary>
/// Shows reminders when they are due. It compares the time of day at least every 30 seconds. A
/// single long timer would be late after the computer was asleep, because it stops in the
/// meantime. Reminders that were due while the app was closed are shown at the next start.
/// </summary>
public sealed class ReminderService : BackgroundService, IReminders
{
    /// <summary>The sender of the reminders.</summary>
    public const string Source = "Reminder";

    /// <summary>The longest time between two checks.</summary>
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    /// <summary>From this delay on, the notification mentions the original time.</summary>
    internal static readonly TimeSpan LateAfter = TimeSpan.FromMinutes(2);

    private readonly Lock _lock = new();
    private readonly IDocumentStore<ReminderDocument> _store;
    private readonly INotificationCenter _notifications;
    private readonly TimeProvider _timeProvider;
    private IReadOnlyList<Reminder> _items;
    private TaskCompletionSource _wakeUp = CreateSignal();

    /// <summary>
    /// Initializes a new instance of the <see cref="ReminderService"/> class with the stored reminders.
    /// </summary>
    /// <param name="store">Keeps the reminders between two starts.</param>
    /// <param name="notifications">Shows the reminders.</param>
    /// <param name="timeProvider">The clock.</param>
    public ReminderService(
        IDocumentStore<ReminderDocument> store,
        INotificationCenter notifications,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
        _notifications = notifications;
        _timeProvider = timeProvider;
        // A file edited by hand can contain empty reminders. Previously they stopped the app.
        TimeZoneInfo timeZone = timeProvider.LocalTimeZone;
        _items = Sort(store.Load().Reminders
            .Where(reminder => reminder is not null)
            .Select(reminder => reminder.InTimeZone(timeZone)));
    }

    /// <inheritdoc/>
    public event Action? Changed;

    /// <inheritdoc/>
    public IReadOnlyList<Reminder> Items
    {
        get
        {
            lock (_lock)
            {
                return _items;
            }
        }
    }

    /// <inheritdoc/>
    public void Add(string text, DateTimeOffset dueAt, ReminderRepeat repeat)
    {
        // In local time, the time of day is the one that is shown and repeated. Previously "in 1440
        // minutes, daily" over the start of daylight saving time showed 10:00 and came at 11:00.
        DateTimeOffset localDueAt = TimeZoneInfo.ConvertTime(dueAt, _timeProvider.LocalTimeZone);
        Reminder reminder = new(Guid.NewGuid(), text, localDueAt, repeat);
        Update(items => [.. items, reminder]);
    }

    /// <inheritdoc/>
    public void Remove(Guid id) => Update(items => items.Where(item => item.Id != id));

    /// <summary>Shows all reminders that are due.</summary>
    internal void ShowDue()
    {
        // The time zone can change while the app is running, for example on a journey.
        TimeZoneInfo timeZone = _timeProvider.LocalTimeZone;
        if (Items.Any(item => !ReferenceEquals(item, item.InTimeZone(timeZone))))
            Update(items => items.Select(item => item.InTimeZone(timeZone)));

        DateTimeOffset now = _timeProvider.GetLocalNow();
        List<Reminder> due = [.. Items.Where(item => item.DueAt <= now)];
        if (due.Count == 0)
            return;

        // Saved first: after a crash, a reminder must not be shown again at every start.
        Update(items => items.SelectMany(item => GetRemaining(item, now)));

        foreach (Reminder reminder in due)
        {
            string text = now - reminder.DueAt >= LateAfter
                ? Strings.LateReminder(reminder.Text, reminder.DueAt)
                : reminder.Text;

            _notifications.Post(
                AppMessages.Create(Source, Strings.Reminder, text, NotificationSeverity.Info),
                isImportant: true);
        }
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            Task wakeUp;
            lock (_lock)
            {
                if (_wakeUp.Task.IsCompleted)
                    _wakeUp = CreateSignal();

                wakeUp = _wakeUp.Task;
            }

            ShowDue();
            await wakeUp.WaitAtMostAsync(GetWait(), _timeProvider, stoppingToken);
        }
    }

    private static TaskCompletionSource CreateSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static IReadOnlyList<Reminder> Sort(IEnumerable<Reminder> items) =>
        [.. items.OrderBy(item => item.DueAt)];

    private IEnumerable<Reminder> GetRemaining(Reminder item, DateTimeOffset now)
    {
        if (item.DueAt > now)
            return [item];

        return item.GetNext(now, _timeProvider.LocalTimeZone) is { } next ? [next] : [];
    }

    private TimeSpan GetWait()
    {
        if (Items is not [{ DueAt: var next }, ..])
            return CheckInterval;

        TimeSpan wait = next - _timeProvider.GetLocalNow();
        return TimeSpan.FromTicks(Math.Clamp(wait.Ticks, 0, CheckInterval.Ticks));
    }

    private void Update(Func<IReadOnlyList<Reminder>, IEnumerable<Reminder>> change)
    {
        lock (_lock)
        {
            _items = Sort(change(_items));
            _store.Save(new ReminderDocument { Reminders = _items });
            _wakeUp.TrySetResult();
        }

        Changed?.Invoke();
    }
}
