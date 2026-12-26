using System.Text.Json.Serialization;
using DeskDuck.Core.Common;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// Remembers the newest notifications, including those that were not shown. They are kept between
/// two starts. All members are thread-safe.
/// </summary>
public sealed class NotificationHistory
{
    /// <summary>How many notifications are kept.</summary>
    public const int MaxRecords = 200;

    private readonly Lock _lock = new();
    private readonly IDocumentStore<NotificationHistoryDocument> _store;
    private readonly TimeProvider _timeProvider;
    private IReadOnlyList<NotificationRecord> _records;

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationHistory"/> class with the stored records.
    /// </summary>
    /// <param name="store">Keeps the records between two starts.</param>
    /// <param name="timeProvider">The clock.</param>
    public NotificationHistory(IDocumentStore<NotificationHistoryDocument> store, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
        _timeProvider = timeProvider;
        // A file edited by hand can contain empty records. Previously they stopped the app.
        _records = [.. store.Load().Records.Where(record => record is not null).Take(MaxRecords)];
    }

    /// <summary>Raised when the records have changed, possibly on a background thread.</summary>
    public event Action? Changed;

    /// <summary>Gets the records. The newest one is the first.</summary>
    public IReadOnlyList<NotificationRecord> Records
    {
        get
        {
            lock (_lock)
            {
                return _records;
            }
        }
    }

    /// <summary>Adds a notification.</summary>
    /// <param name="message">The notification.</param>
    /// <param name="outcome">What happened to it.</param>
    public void Add(NotificationMessage message, NotificationOutcome outcome)
    {
        NotificationRecord record = new(_timeProvider.GetUtcNow(), message, outcome);
        Update(records => [record, .. records.Take(MaxRecords - 1)]);
    }

    /// <summary>Removes all records.</summary>
    public void Clear() => Update(_ => []);

    private void Update(Func<IReadOnlyList<NotificationRecord>, IReadOnlyList<NotificationRecord>> change)
    {
        lock (_lock)
        {
            _records = change(_records);
            _store.Save(new NotificationHistoryDocument { Records = _records });
        }

        Changed?.Invoke();
    }
}

/// <summary>The stored form of the history.</summary>
public sealed class NotificationHistoryDocument
{
    /// <summary>Gets the records. The newest one is the first.</summary>
    public IReadOnlyList<NotificationRecord> Records { get; init; } = [];
}

/// <summary>A notification in the history.</summary>
/// <param name="Time">When it was shown or held back.</param>
/// <param name="Message">The notification.</param>
/// <param name="Outcome">What happened to it.</param>
public sealed record NotificationRecord(
    DateTimeOffset Time,
    NotificationMessage Message,
    NotificationOutcome Outcome);

/// <summary>What happened to a notification in the history.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<NotificationOutcome>))]
public enum NotificationOutcome
{
    /// <summary>It was visible.</summary>
    Shown,

    /// <summary>It was not shown because of "do not disturb" or "close all".</summary>
    Missed,

    /// <summary>Its sender is muted.</summary>
    Muted,
}
