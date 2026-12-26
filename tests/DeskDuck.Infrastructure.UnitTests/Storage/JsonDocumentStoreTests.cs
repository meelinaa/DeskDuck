using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Reminders;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.Messaging;
using DeskDuck.Infrastructure.Storage;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Infrastructure.UnitTests.Storage;

public sealed class JsonDocumentStoreTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly ListLogger<JsonDocumentStoreTests> _logger = new();

    private string File => _directory.GetFile("document.json");

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void MissingFile_IsAnEmptyDocument()
    {
        Assert.Empty(Create<ReminderDocument>().Load().Reminders);
        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public void Reminders_AreKept()
    {
        Reminder reminder = new(
            Guid.NewGuid(), "Wasser trinken – jetzt!", TestTime.At("2026-11-30 09:00"), ReminderRepeat.Weekdays);

        Create<ReminderDocument>().Save(new ReminderDocument { Reminders = [reminder] });

        Reminder loaded = Assert.Single(Create<ReminderDocument>().Load().Reminders);
        Assert.Equal(reminder, loaded);

        // The next time is calculated from the local time, so the offset must not be lost.
        Assert.Equal(reminder.DueAt.Offset, loaded.DueAt.Offset);
    }

    [Fact]
    public void Notifications_AreKept()
    {
        NotificationRecord record = new(
            TestTime.At("2026-11-30 09:00"),
            new NotificationMessage { Source = "CI", Title = "Build", Text = "Fertig", Link = "https://example.com" },
            NotificationOutcome.Missed);

        Create<NotificationHistoryDocument>().Save(new NotificationHistoryDocument { Records = [record] });

        Assert.Equal([record], Create<NotificationHistoryDocument>().Load().Records);
    }

    [Fact]
    public void Conversations_AreKept()
    {
        ChatConversation conversation = new(
            Guid.NewGuid(),
            TestTime.At("2026-11-30 09:00"),
            [new ChatEntry(true, "Hallo"), new ChatEntry(false, "Quack!\nWie geht's?")]);

        Create<ChatDocument>().Save(new ChatDocument { Conversations = [conversation] });

        ChatConversation loaded = Assert.Single(Create<ChatDocument>().Load().Conversations);
        Assert.Equal(conversation.Entries, loaded.Entries);
        Assert.Equal((conversation.Id, conversation.UpdatedAt), (loaded.Id, loaded.UpdatedAt));
    }

    [Fact]
    public void DoNotDisturbAndBroker_AreKept()
    {
        DateTimeOffset until = TestTime.At("2026-11-30 09:00");
        Create<DoNotDisturbDocument>().Save(new DoNotDisturbDocument { IsOn = true, Until = until });
        DoNotDisturbDocument loaded = Create<DoNotDisturbDocument>().Load();
        Assert.Equal((true, until), (loaded.IsOn, loaded.Until));

        Create<BrokerDocument>().Save(new BrokerDocument { HasConnected = true });
        Assert.True(Create<BrokerDocument>().Load().HasConnected);
    }

    // The next save would otherwise delete what is left of the old content.
    [Theory]
    [InlineData("{ broken")]
    [InlineData("")]
    [InlineData("[]")]
    public void BrokenFile_IsKeptUnderAnotherName(string content)
    {
        System.IO.File.WriteAllText(File, content);

        Assert.Empty(Create<ReminderDocument>().Load().Reminders);
        Create<ReminderDocument>().Save(new ReminderDocument());

        Assert.Equal(content, System.IO.File.ReadAllText(File + ".broken"));
        Assert.Equal(1, _logger.Count(LogLevel.Warning));
    }

    // Previously these were read without an error, and the app failed at every start until the
    // file was deleted by hand.
    [Theory]
    [InlineData("""{ "Reminders": null }""")]
    [InlineData("""{ "Reminders": [ { "Id": "4f1c3c2e-6d0a-4b62-9a51-3c2f8f5d2a10", "Text": null, "DueAt": "2026-11-30T09:00:00+01:00", "Repeat": "Once" } ] }""")]
    public void NullWhereNoneIsAllowed_CountsAsADamagedFile(string content)
    {
        System.IO.File.WriteAllText(File, content);

        Assert.Empty(Create<ReminderDocument>().Load().Reminders);
        Assert.Equal(content, System.IO.File.ReadAllText(File + ".broken"));
    }

    [Fact]
    public void NullMessageInTheHistory_CountsAsADamagedFile()
    {
        System.IO.File.WriteAllText(
            File, """{ "Records": [ { "Time": "2026-11-30T09:00:00+01:00", "Message": null, "Outcome": "Shown" } ] }""");

        Assert.Empty(Create<NotificationHistoryDocument>().Load().Records);
        Assert.True(System.IO.File.Exists(File + ".broken"));
    }

    // Previously the next save replaced the file with the empty document that was loaded instead.
    [Fact]
    public void FileThatCouldNotBeRead_IsKeptBeforeItIsReplaced()
    {
        Create<BrokerDocument>().Save(new BrokerDocument { HasConnected = true });
        string original = System.IO.File.ReadAllText(File);
        JsonDocumentStore<BrokerDocument> store = Create<BrokerDocument>();
        using (new FileStream(File, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.False(store.Load().HasConnected);

        store.Save(new BrokerDocument());

        Assert.Equal(original, System.IO.File.ReadAllText(File + ".unread"));
        Assert.False(Create<BrokerDocument>().Load().HasConnected);
    }

    [Fact]
    public void FileThatIsStillLocked_IsNotReplaced()
    {
        Create<BrokerDocument>().Save(new BrokerDocument { HasConnected = true });
        JsonDocumentStore<BrokerDocument> store = Create<BrokerDocument>();
        using (new FileStream(File, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(store.Load().HasConnected);
            store.Save(new BrokerDocument());
        }

        Assert.True(Create<BrokerDocument>().Load().HasConnected);
        Assert.Equal(1, _logger.Count(LogLevel.Error));
    }

    [Fact]
    public void Null_IsAnEmptyDocument()
    {
        System.IO.File.WriteAllText(File, "null");

        Assert.Empty(Create<ReminderDocument>().Load().Reminders);
    }

    [Fact]
    public void Save_CreatesTheFolderAndLeavesNoTemporaryFile()
    {
        Directory.Delete(_directory.FullPath);

        Create<ReminderDocument>().Save(new ReminderDocument());

        Assert.Equal([File], Directory.GetFiles(_directory.FullPath));
    }

    // The app also works without its stored data, for example if the disk is full.
    [Fact]
    public void ProblemsWithTheFile_AreOnlyLogged()
    {
        // A folder with the same name makes reading and writing fail on every operating system.
        Directory.CreateDirectory(File);

        Create<ReminderDocument>().Save(new ReminderDocument());

        Assert.Equal(1, _logger.Count(LogLevel.Error));
        Assert.Empty(Create<ReminderDocument>().Load().Reminders);
    }

    // For example, while a backup program reads it. The content must not be lost.
    [Fact]
    public void LockedFile_IsKept()
    {
        Create<BrokerDocument>().Save(new BrokerDocument { HasConnected = true });

        using (new FileStream(File, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.False(Create<BrokerDocument>().Load().HasConnected);

        Assert.True(Create<BrokerDocument>().Load().HasConnected);
        Assert.Equal(1, _logger.Count(LogLevel.Warning));
        Assert.False(System.IO.File.Exists(File + ".broken"));
    }

    [Fact]
    public async Task SeveralThreads_DoNotDamageTheFile()
    {
        JsonDocumentStore<BrokerDocument> store = Create<BrokerDocument>();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 25; i++)
            {
                store.Save(new BrokerDocument { HasConnected = true });
                Assert.True(store.Load().HasConnected);
            }
        })));

        Assert.Empty(_logger.Entries);
    }

    private JsonDocumentStore<TDocument> Create<TDocument>()
        where TDocument : class, new() =>
        new(AppPaths.Create(_directory.FullPath, _directory.FullPath), "document.json", _logger);
}
