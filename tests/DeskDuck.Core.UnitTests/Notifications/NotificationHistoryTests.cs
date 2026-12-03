using DeskDuck.Core.Features.Notifications;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class NotificationHistoryTests
{
    private readonly FakeTimeProvider _time = TestTime.CreateClock("2026-11-30 09:00");
    private readonly MemoryStore<NotificationHistoryDocument> _store = new();

    [Fact]
    public void Records_SurviveARestart()
    {
        NotificationHistory history = new(_store, _time);
        history.Add(Create("One"), NotificationOutcome.Shown);
        _time.Advance(TimeSpan.FromMinutes(1));
        history.Add(Create("Two"), NotificationOutcome.Muted);

        NotificationHistory restarted = new(_store, _time);

        Assert.Equal(["Two", "One"], restarted.Records.Select(record => record.Message.DisplayText));
        Assert.Equal(TestTime.At("2026-11-30 09:01"), restarted.Records[0].Time);
        Assert.Equal(NotificationOutcome.Muted, restarted.Records[0].Outcome);
    }

    // A file edited by hand. Previously an empty record stopped the app at every start.
    [Fact]
    public void EmptyRecordsInTheFile_AreSkipped()
    {
        NotificationRecord record = new(TestTime.At("2026-11-30 08:00"), Create("One"), NotificationOutcome.Shown);
        _store.Document = new NotificationHistoryDocument { Records = [null!, record] };

        Assert.Equal([record], new NotificationHistory(_store, _time).Records);
    }

    [Fact]
    public void OnlyTheNewestRecords_AreKept()
    {
        NotificationHistory history = new(_store, _time);

        for (int i = 1; i <= NotificationHistory.MaxRecords + 5; i++)
            history.Add(Create($"{i}"), NotificationOutcome.Shown);

        Assert.Equal(NotificationHistory.MaxRecords, history.Records.Count);
        Assert.Equal($"{NotificationHistory.MaxRecords + 5}", history.Records[0].Message.DisplayText);
        Assert.Equal("6", history.Records[^1].Message.DisplayText);
    }

    [Fact]
    public void Clear_RemovesEverything()
    {
        NotificationHistory history = new(_store, _time);
        history.Add(Create("One"), NotificationOutcome.Shown);
        int changes = 0;
        history.Changed += () => changes++;

        history.Clear();

        Assert.Empty(history.Records);
        Assert.Empty(_store.Document.Records);
        Assert.Equal(1, changes);
    }

    private static NotificationMessage Create(string text) => new() { Text = text };
}
