using DeskDuck.Core.Features.Chat;
using DeskDuck.TestSupport;

namespace DeskDuck.Core.UnitTests.Chat;

public sealed class ChatHistoryTests
{
    private readonly MemoryStore<ChatDocument> _store = new();
    private readonly ChatHistory _history;

    public ChatHistoryTests() => _history = new ChatHistory(_store);

    [Fact]
    public void Conversations_SurviveARestart()
    {
        ChatConversation first = Create("First");
        ChatConversation second = Create("Second");
        _history.Save(first);
        _history.Save(second);

        Assert.Equal([second, first], new ChatHistory(_store).Conversations);
    }

    [Fact]
    public void ChangedConversation_ReplacesItsEarlierVersion()
    {
        ChatConversation first = Create("First");
        _history.Save(first);
        _history.Save(Create("Second"));

        ChatConversation longer = first with { Entries = [.. first.Entries, new ChatEntry(false, "Answer")] };
        _history.Save(longer);

        Assert.Equal(2, _history.Conversations.Count);
        Assert.Equal(longer, _history.Conversations[0]);
    }

    [Fact]
    public void OnlyTheNewestConversations_AreKept()
    {
        for (int i = 1; i <= ChatHistory.MaxConversations + 2; i++)
            _history.Save(Create($"{i}"));

        Assert.Equal(ChatHistory.MaxConversations, _history.Conversations.Count);
        Assert.Equal("3", _history.Conversations[^1].GetTitle());
    }

    [Fact]
    public void Delete_RemovesOneConversation()
    {
        ChatConversation first = Create("First");
        _history.Save(first);
        _history.Save(Create("Second"));

        _history.Delete(first.Id);

        Assert.Equal("Second", Assert.Single(_store.Document.Conversations).GetTitle());
    }

    [Theory]
    [InlineData("  Short \n question ", "Short   question")]
    [InlineData("1234567890123456789012345678901234567890", "1234567890123456789012345678901234567890")]
    [InlineData("123456789012345678901234567890123456789 12", "123456789012345678901234567890123456789 …")]
    public void Title_IsTheBeginningOfTheFirstQuestion(string question, string expected)
    {
        ChatConversation conversation = new(
            Guid.NewGuid(),
            DateTimeOffset.UnixEpoch,
            [new ChatEntry(false, "Hello"), new ChatEntry(true, question), new ChatEntry(true, "Other")]);

        Assert.Equal(expected, conversation.GetTitle());
    }

    [Fact]
    public void Title_WithoutAQuestion_IsEmpty() =>
        Assert.Empty(new ChatConversation(Guid.NewGuid(), DateTimeOffset.UnixEpoch, []).GetTitle());

    private static ChatConversation Create(string question) =>
        new(Guid.NewGuid(), DateTimeOffset.UnixEpoch, [new ChatEntry(true, question)]);
}
