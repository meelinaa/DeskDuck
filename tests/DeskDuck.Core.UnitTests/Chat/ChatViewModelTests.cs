using DeskDuck.Core.Features.Chat;
using DeskDuck.TestSupport;

namespace DeskDuck.Core.UnitTests.Chat;

public sealed class ChatViewModelTests : IDisposable
{
    private readonly FakeChatService _service = new();
    private readonly ChatViewModel _viewModel;

    public ChatViewModelTests() => _viewModel = new ChatViewModel(_service);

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
    }

    // Previously the window always showed "Online".
    [Fact]
    public async Task LoadModels_WhenTheServiceIsUnavailable_ShowsOffline()
    {
        _service.ModelError = new ChatServiceException("down");

        await _viewModel.LoadModelsAsync();

        Assert.False(_viewModel.IsOnline);
        Assert.StartsWith("Offline", _viewModel.StatusText, StringComparison.Ordinal);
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
        _service.CompleteReply(new ChatServiceException("Ollama ist weg"));
        await sending.WaitAsync(Wait.Timeout);

        ChatMessage error = _viewModel.Messages[^1];
        Assert.Equal("Ollama ist weg", error.Text);
        Assert.False(error.IsPartOfConversation);
        Assert.Equal("Halbe Ant", _viewModel.Messages[^2].Text);
        Assert.False(_viewModel.IsTyping);

        await SendAsync("Zweite");
        Assert.Equal(["Erste", "Halbe Ant", "Zweite"], _service.Requests[1].History);
    }

    [Fact]
    public async Task WhenTheReplyFailsImmediately_OnlyTheErrorIsShown()
    {
        _service.CompleteReply(new ChatServiceException("Ollama ist weg"));

        await SendAsync("Hallo");

        Assert.Equal(
            ["Hallo", "Ollama ist weg"],
            _viewModel.Messages.Skip(1).Select(message => message.Text));
    }

    [Fact]
    public async Task LongChats_OnlySendTheNewestMessages()
    {
        for (int i = 0; i < ChatViewModel.MaxHistoryMessages + 10; i++)
            _viewModel.Messages.Add(new ChatMessage { Text = $"Alt {i}" });
        _service.CompleteReply();

        await SendAsync("Neu");

        IReadOnlyList<string> history = Assert.Single(_service.Requests).History;
        Assert.Equal(ChatViewModel.MaxHistoryMessages, history.Count);
        Assert.Equal("Neu", history[^1]);
    }

    private Task SendAsync(string text)
    {
        _viewModel.InputText = text;
        return _viewModel.SendMessageCommand.ExecuteAsync(null);
    }
}
