using DeskDuck.Core.Features.Chat;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Chat;

public sealed class ChatViewModelTests : IDisposable
{
    private readonly FakeChatService _service = new();
    private readonly MemoryStore<ChatDocument> _store = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ChatViewModel _viewModel;

    public ChatViewModelTests() => _viewModel = Create();

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public void NewChat_ShowsAGreetingThatTheModelDoesNotSee()
    {
        ChatMessage greeting = Assert.Single(_viewModel.Messages);

        Assert.Contains("Quack", greeting.Text, StringComparison.Ordinal);
        Assert.False(greeting.IsUser);
        Assert.False(greeting.IsPartOfConversation);
    }

    // Previously a placeholder such as "Lade Modelle..." was sent to Ollama as the model name.
    [Fact]
    public async Task Send_BeforeTheModelsAreLoaded_UsesTheDefaultModel()
    {
        _service.CompleteReply();

        await SendAsync("Hallo");

        Assert.Empty(_viewModel.Models);
        Assert.Null(Assert.Single(_service.Requests).Model);
    }

    // Previously "llama3.2:latest" was always preselected, no matter what was configured.
    [Theory]
    [InlineData("mistral:latest", "mistral:latest")]
    [InlineData("mistral", "mistral:latest")]
    [InlineData("MISTRAL:latest", "mistral:latest")]
    [InlineData("not-installed", "llama3.2:latest")]
    public async Task LoadModels_PreselectsTheConfiguredModel(string configured, string expected)
    {
        _service.DefaultModel = configured;
        _service.Models = ["llama3.2:latest", "mistral:latest"];

        await _viewModel.LoadModelsAsync();

        Assert.Equal(expected, _viewModel.SelectedModel);
        Assert.Equal(_service.Models, _viewModel.Models);
        Assert.True(_viewModel.IsOnline);
        Assert.Equal("Online", _viewModel.StatusText);
    }

    [Fact]
    public async Task LoadModels_WithoutInstalledModels_ExplainsTheProblem()
    {
        await _viewModel.LoadModelsAsync();

        Assert.Null(_viewModel.SelectedModel);
        Assert.Empty(_viewModel.Models);
        Assert.Equal("Kein Modell installiert", _viewModel.StatusText);
        Assert.True(_viewModel.CanReconnect);
    }

    // Previously the window had to be closed and opened again after Ollama was started late.
    [Fact]
    public async Task ConnectingAgain_AfterALateStart_LoadsTheModels()
    {
        _service.IsAvailable = false;
        await _viewModel.LoadModelsAsync();
        Assert.True(_viewModel.CanReconnect);

        _service.IsAvailable = true;
        _service.Models = ["mistral:latest"];
        await _viewModel.LoadModelsCommand.ExecuteAsync(null);

        Assert.Equal("mistral:latest", _viewModel.SelectedModel);
        Assert.True(_viewModel.IsOnline);
        Assert.False(_viewModel.CanReconnect);
    }

    // Sending works after a late start, but the list of models is still missing.
    [Fact]
    public async Task AfterASuccessfulReplyWithoutModels_ConnectingAgainIsStillPossible()
    {
        _service.CompleteReply();

        await SendAsync("Hallo");

        Assert.True(_viewModel.IsOnline);
        Assert.True(_viewModel.CanReconnect);
    }

    [Fact]
    public async Task WhileAToolIsUsed_ItsNameIsShown()
    {
        Task sending = SendAsync("Wie voll ist mein Akku?");
        Assert.Equal("DeskDuck überlegt …", _viewModel.ActivityText);

        _service.StartTool("Akkustand");
        await Wait.UntilAsync(
            () => _viewModel.ActivityText == "DeskDuck fragt ab: Akkustand", "the tool is shown");
        _service.SendChunk("80 %");
        _service.CompleteReply();
        await sending.WaitAsync(Wait.Timeout);

        Assert.Equal("80 %", _viewModel.Messages[^1].Text);
    }

    [Fact]
    public async Task Conversation_IsStoredAndOpenedAgainAfterARestart()
    {
        Assert.False(_viewModel.HasConversations);
        _service.SendChunk("Quack!");
        _service.CompleteReply();
        await SendAsync("Hallo");
        Assert.Equal("Hallo", Assert.Single(_viewModel.Conversations).Title);
        Assert.True(_viewModel.HasConversations);

        using ChatViewModel restarted = Create();

        Assert.Equal(["Hallo", "Quack!"], restarted.Messages.Skip(1).Select(message => message.Text));
        Assert.True(restarted.Messages[1].IsUser);
        Assert.False(restarted.Messages[0].IsPartOfConversation);
    }

    [Fact]
    public async Task NewChat_StartsASecondConversation()
    {
        _service.CompleteReply();
        await SendAsync("Erstes Thema");
        _viewModel.NewChatCommand.Execute(null);
        Assert.Single(_viewModel.Messages);
        await SendAsync("Zweites Thema");
        Assert.Equal(["Zweites Thema"], _service.Requests[1].History);
        Assert.Equal(["Zweites Thema", "Erstes Thema"], _viewModel.Conversations.Select(item => item.Title));

        _viewModel.Open(_viewModel.Conversations[1].Id);
        Assert.Equal("Erstes Thema", _viewModel.Messages[1].Text);
        await SendAsync("Weiter");

        Assert.Equal(2, _store.Document.Conversations.Count);
        Assert.Equal(["Erstes Thema", "Weiter"], _service.Requests[2].History);
    }

    [Fact]
    public async Task Delete_RemovesTheConversationAndAlsoClosesIt()
    {
        _service.CompleteReply();
        await SendAsync("Erstes Thema");
        _viewModel.NewChatCommand.Execute(null);
        await SendAsync("Zweites Thema");

        _viewModel.Delete(_viewModel.Conversations[1].Id);
        Assert.Equal("Zweites Thema", _viewModel.Messages[1].Text);

        _viewModel.Delete(_viewModel.Conversations[0].Id);
        Assert.Single(_viewModel.Messages);
        Assert.False(_viewModel.HasConversations);
        Assert.Empty(_store.Document.Conversations);
    }

    // Otherwise, the rest of the reply would end up in the wrong conversation.
    [Fact]
    public async Task DuringAReply_TheConversationCannotBeChanged()
    {
        ChatConversation stored = new(Guid.NewGuid(), _time.GetUtcNow(), [new ChatEntry(true, "Alt")]);
        _store.Document = new ChatDocument { Conversations = [stored] };
        using ChatViewModel viewModel = Create();
        viewModel.NewChatCommand.Execute(null);
        viewModel.InputText = "Neu";
        Task sending = viewModel.SendMessageCommand.ExecuteAsync(null);

        Assert.False(viewModel.CanSwitch);
        Assert.False(viewModel.NewChatCommand.CanExecute(null));
        viewModel.Open(stored.Id);
        viewModel.Delete(stored.Id);
        Assert.Equal("Neu", viewModel.Messages[1].Text);

        _service.CompleteReply();
        await sending.WaitAsync(Wait.Timeout);
        Assert.True(viewModel.NewChatCommand.CanExecute(null));
        Assert.Equal(2, _store.Document.Conversations.Count);
    }

    [Fact]
    public async Task WhenSavingIsTurnedOff_NothingIsStoredOrOpened()
    {
        ChatConversation stored = new(Guid.NewGuid(), _time.GetUtcNow(), [new ChatEntry(true, "Alt")]);
        _store.Document = new ChatDocument { Conversations = [stored] };
        using ChatViewModel viewModel = Create(new ChatOptions { SaveConversations = false });
        Assert.Single(viewModel.Messages);

        _service.CompleteReply();
        viewModel.InputText = "Geheim";
        await viewModel.SendMessageCommand.ExecuteAsync(null);

        Assert.Equal([stored], _store.Document.Conversations);
    }

    // Error messages are only meant for the user at this moment.
    [Fact]
    public async Task StoredConversation_ContainsNoErrorsOrEmptyReplies()
    {
        _service.FailReply(new ServiceUnavailable());

        await SendAsync("Hallo");

        ChatConversation stored = Assert.Single(_store.Document.Conversations);
        Assert.Equal([new ChatEntry(true, "Hallo")], stored.Entries);
    }

    // Previously the window always showed "Online".
    [Fact]
    public async Task LoadModels_WhenTheServiceIsUnavailable_ShowsOffline()
    {
        _service.IsAvailable = false;

        await _viewModel.LoadModelsAsync();

        Assert.False(_viewModel.IsOnline);
        Assert.StartsWith("Offline", _viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadModels_WhenTheConnectionIsNotEncrypted_ExplainsWhy()
    {
        _service.Refused = new UnencryptedConnection("192.168.1.5");

        await _viewModel.LoadModelsAsync();

        Assert.False(_viewModel.IsOnline);
        Assert.Contains("192.168.1.5", _viewModel.Messages[^1].Text, StringComparison.Ordinal);
        Assert.Contains("https", _viewModel.Messages[^1].Text, StringComparison.Ordinal);
        Assert.False(_viewModel.Messages[^1].IsPartOfConversation);
    }

    [Fact]
    public async Task LoadModels_WhenTheWindowIsClosed_EndsQuietly()
    {
        _service.ModelsNeverArrive = true;
        string statusBefore = _viewModel.StatusText;
        Task loading = _viewModel.LoadModelsAsync();

        _viewModel.Dispose();
        await loading.WaitAsync(Wait.Timeout);

        Assert.Equal(statusBefore, _viewModel.StatusText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Send_WithoutText_IsNotPossible(string input)
    {
        _viewModel.InputText = input;

        Assert.False(_viewModel.SendMessageCommand.CanExecute(null));
    }

    [Fact]
    public async Task Send_ShowsTheStreamedReply()
    {
        _viewModel.SelectedModel = "mistral:latest";
        Task sending = SendAsync("  Hallo Ente!  ");

        Assert.True(_viewModel.IsTyping);
        Assert.Empty(_viewModel.InputText);
        Assert.Equal("Hallo Ente!", _viewModel.Messages[1].Text);
        Assert.True(_viewModel.Messages[1].IsUser);

        _service.SendChunk("Quack ");
        await Wait.UntilAsync(() => _viewModel.Messages[2].Text == "Quack ", "the first part arrived");
        _service.SendChunk("quack!");
        _service.CompleteReply();
        await sending.WaitAsync(Wait.Timeout);

        Assert.Equal("Quack quack!", _viewModel.Messages[2].Text);
        Assert.False(_viewModel.IsTyping);
        Assert.True(_viewModel.IsOnline);
        Assert.Equal("mistral:latest", _service.Requests[0].Model);
        Assert.Equal(["Hallo Ente!"], _service.Requests[0].History);
    }

    // Previously a second message could be sent at any time, which mixed up the two replies.
    [Fact]
    public async Task Send_WhileAReplyIsRunning_IsNotPossible()
    {
        Task sending = SendAsync("Erste Nachricht");

        _viewModel.InputText = "Zweite Nachricht";
        Assert.False(_viewModel.SendMessageCommand.CanExecute(null));

        _service.SendChunk("Antwort");
        _service.CompleteReply();
        await sending.WaitAsync(Wait.Timeout);

        Assert.True(_viewModel.SendMessageCommand.CanExecute(null));
        Assert.Single(_service.Requests);
    }

    [Fact]
    public async Task Cancel_KeepsTheTextThatAlreadyArrived()
    {
        Task sending = SendAsync("Erzähl mir etwas");
        _service.SendChunk("Es war einmal");
        await Wait.UntilAsync(() => _viewModel.Messages[^1].Text.Length > 0, "the first part arrived");

        _viewModel.SendMessageCancelCommand.Execute(null);
        await sending.WaitAsync(Wait.Timeout);

        Assert.Equal("Es war einmal", _viewModel.Messages[^1].Text);
        Assert.False(_viewModel.IsTyping);
        Assert.True(_service.WasCanceled);
    }

    [Fact]
    public async Task Cancel_BeforeTheReplyStarts_RemovesTheEmptyBubble()
    {
        Task sending = SendAsync("Hallo");

        _viewModel.SendMessageCancelCommand.Execute(null);
        await sending.WaitAsync(Wait.Timeout);

        Assert.Equal(2, _viewModel.Messages.Count);
        Assert.True(_viewModel.Messages[^1].IsUser);
    }

    // Previously the model kept generating in the background after the window was closed.
    [Fact]
    public async Task Dispose_StopsARunningReply()
    {
        Task sending = SendAsync("Hallo");

        _viewModel.Dispose();
        await sending.WaitAsync(Wait.Timeout);

        Assert.True(_service.WasCanceled);
        Assert.False(_viewModel.IsTyping);
    }

    // Previously error texts were sent to the model as if it had written them.
    [Fact]
    public async Task WhenTheReplyFails_TheModelNeverSeesTheError()
    {
        Task sending = SendAsync("Erste");
        _service.SendChunk("Halbe Ant");
        _service.FailReply(new ReplyFailed());
        await sending.WaitAsync(Wait.Timeout);

        ChatMessage error = _viewModel.Messages[^1];
        Assert.Contains("nicht vollständig", error.Text, StringComparison.Ordinal);
        Assert.False(error.IsPartOfConversation);
        Assert.Equal("Halbe Ant", _viewModel.Messages[^2].Text);
        Assert.False(_viewModel.IsTyping);

        _service.CompleteReply();
        await SendAsync("Zweite");
        Assert.Equal(["Erste", "Halbe Ant", "Zweite"], _service.Requests[1].History);
    }

    [Fact]
    public async Task WhenTheReplyFailsImmediately_OnlyTheErrorIsShown()
    {
        _service.FailReply(new EmptyReply());

        await SendAsync("Hallo");

        Assert.Equal(3, _viewModel.Messages.Count);
        Assert.Equal("Hallo", _viewModel.Messages[1].Text);
        Assert.Contains("keine Antwort", _viewModel.Messages[2].Text, StringComparison.Ordinal);
    }

    public static TheoryData<ChatFailure, string, bool> Failures() => new()
    {
        { new ServiceUnavailable(), "Läuft Ollama?", false },
        { new ModelNotInstalled("mistral"), "ollama pull mistral", true },
        { new ReplyFailed(), "nicht vollständig", true },
        { new EmptyReply(), "keine Antwort", true },
        { new UnencryptedConnection("192.168.1.5"), "Ohne Verschlüsselung schicke ich unseren Chat nicht an 192.168.1.5", false },
    };

    // Previously the window kept showing "Online" after Ollama had been closed, and a missing
    // model was reported as if Ollama was not running.
    [Theory]
    [MemberData(nameof(Failures))]
    public async Task EveryFailure_IsExplainedAndUpdatesTheStatus(ChatFailure failure, string expected, bool isOnline)
    {
        await _viewModel.LoadModelsAsync();
        _service.FailReply(failure);

        await SendAsync("Hallo");

        Assert.Contains(expected, _viewModel.Messages[^1].Text, StringComparison.Ordinal);
        Assert.Equal(isOnline, _viewModel.IsOnline);
        Assert.StartsWith(isOnline ? "Online" : "Offline", _viewModel.StatusText, StringComparison.Ordinal);
        Assert.False(_viewModel.IsTyping);
    }

    [Fact]
    public async Task LongChats_OnlySendTheNewestMessages()
    {
        for (int i = 0; i < ChatViewModel.MaxHistoryMessages + 10; i++)
            _viewModel.Messages.Add(new ChatMessage { Text = $"Alt {i}", IsUser = true });
        _service.CompleteReply();

        await SendAsync("Neu");

        IReadOnlyList<string> history = Assert.Single(_service.Requests).History;
        Assert.Equal(ChatViewModel.MaxHistoryMessages, history.Count);
        Assert.Equal("Neu", history[^1]);
    }

    // Previously a long chat started with an answer whose question was missing.
    [Fact]
    public async Task LongChats_StartWithAQuestion()
    {
        for (int i = 0; i < ChatViewModel.MaxHistoryMessages; i++)
        {
            _viewModel.Messages.Add(new ChatMessage { Text = $"Frage {i}", IsUser = true });
            _viewModel.Messages.Add(new ChatMessage { Text = $"Antwort {i}" });
        }

        _service.CompleteReply();

        await SendAsync("Neu");

        IReadOnlyList<string> history = Assert.Single(_service.Requests).History;
        Assert.StartsWith("Frage", history[0], StringComparison.Ordinal);
        Assert.Equal("Neu", history[^1]);
    }

    private ChatViewModel Create(ChatOptions? options = null) => new(
        _service, new ChatHistory(_store), LiveOptionsFactory.Create(options ?? new ChatOptions()), _time);

    private Task SendAsync(string text)
    {
        _viewModel.InputText = text;
        return _viewModel.SendMessageCommand.ExecuteAsync(null);
    }
}
