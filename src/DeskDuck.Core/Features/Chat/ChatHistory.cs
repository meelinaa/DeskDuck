using DeskDuck.Core.Common;

namespace DeskDuck.Core.Features.Chat;

/// <summary>Keeps the conversations between two starts. All members are thread-safe.</summary>
public sealed class ChatHistory
{
    /// <summary>How many conversations are kept.</summary>
    public const int MaxConversations = 50;

    /// <summary>How many messages of a conversation are kept. The model only sees the last 20.</summary>
    public const int MaxEntries = 100;

    /// <summary>How many characters of a message are kept.</summary>
    public const int MaxEntryLength = 8000;

    private readonly Lock _lock = new();
    private readonly IDocumentStore<ChatDocument> _store;
    private IReadOnlyList<ChatConversation> _conversations;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatHistory"/> class with the stored conversations.
    /// </summary>
    /// <param name="store">Keeps the conversations.</param>
    public ChatHistory(IDocumentStore<ChatDocument> store)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;

        // A file edited by hand can contain empty entries. Previously they made the chat window
        // fail every time it was opened.
        _conversations =
        [
            .. store.Load().Conversations
                .Where(conversation => conversation is not null)
                .Select(conversation => conversation.Entries.Any(entry => entry is null)
                    ? conversation with { Entries = [.. conversation.Entries.Where(entry => entry is not null)] }
                    : conversation),
        ];
    }

    /// <summary>Gets the conversations. The newest one is the first.</summary>
    public IReadOnlyList<ChatConversation> Conversations
    {
        get
        {
            lock (_lock)
            {
                return _conversations;
            }
        }
    }

    /// <summary>Adds a conversation or replaces its earlier version.</summary>
    /// <param name="conversation">The conversation.</param>
    public void Save(ChatConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);

        // Previously only the number of conversations was limited. One long conversation made the
        // file grow without end, and it is written after every answer.
        bool isTooLong = conversation.Entries.Count > MaxEntries
            || conversation.Entries.Any(entry => entry.Text.Length > MaxEntryLength);
        ChatConversation limited = !isTooLong ? conversation : conversation with
        {
            Entries =
            [
                .. conversation.Entries
                    .TakeLast(MaxEntries)
                    .Select(entry => entry with { Text = ChatConversation.Shorten(entry.Text, MaxEntryLength) }),
            ],
        };

        Update(others => [limited, .. others.Where(other => other.Id != conversation.Id).Take(MaxConversations - 1)]);
    }

    /// <summary>Deletes a conversation.</summary>
    /// <param name="id">The conversation.</param>
    public void Delete(Guid id) => Update(others => [.. others.Where(other => other.Id != id)]);

    private void Update(Func<IReadOnlyList<ChatConversation>, IReadOnlyList<ChatConversation>> change)
    {
        lock (_lock)
        {
            _conversations = change(_conversations);
            _store.Save(new ChatDocument { Conversations = _conversations });
        }
    }
}

/// <summary>The stored conversations.</summary>
public sealed class ChatDocument
{
    /// <summary>Gets the conversations. The newest one is the first.</summary>
    public IReadOnlyList<ChatConversation> Conversations { get; init; } = [];
}

/// <summary>A stored conversation.</summary>
/// <param name="Id">Identifies the conversation.</param>
/// <param name="UpdatedAt">When the last message was added.</param>
/// <param name="Entries">The messages.</param>
public sealed record ChatConversation(Guid Id, DateTimeOffset UpdatedAt, IReadOnlyList<ChatEntry> Entries)
{
    private const int MaxTitleLength = 40;

    /// <summary>Returns the beginning of the first question as the title.</summary>
    public string GetTitle()
    {
        string title = (Entries.FirstOrDefault(entry => entry.IsUser)?.Text ?? string.Empty)
            .ReplaceLineEndings(" ")
            .Trim();

        return Shorten(title, MaxTitleLength);
    }

    /// <summary>
    /// Cuts a text and marks the end. An emoji consists of two characters, and it is never cut in
    /// half; previously half of it appeared at the end of the title.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">The longest text without the mark.</param>
    internal static string Shorten(string text, int maxLength)
    {
        if (text.Length <= maxLength)
            return text;

        int length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
        return $"{text.AsSpan(0, length).TrimEnd()} …";
    }
}

/// <summary>A message in a stored conversation.</summary>
/// <param name="IsUser">Whether the user wrote it.</param>
/// <param name="Text">The text.</param>
public sealed record ChatEntry(bool IsUser, string Text);
