using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskDuck.Core.Common;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Chat;

/// <summary>
/// View model of the chat window: messages, conversations, models, connection status and sending.
/// Dispose it when the window closes, which also stops a reply that is still running.
/// </summary>
public sealed partial class ChatViewModel : ObservableObject, IDisposable
{
    /// <summary>
    /// How many messages the model gets to see. Without a limit, every request of a long chat
    /// would be slower than the one before.
    /// </summary>
    internal const int MaxHistoryMessages = 20;

    private readonly IChatService _chatService;
    private readonly ChatHistory _history;
    private readonly LiveOptions<ChatOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _lifetime = new();
    private Guid _conversationId = Guid.NewGuid();
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatViewModel"/> class with the latest conversation.
    /// </summary>
    /// <param name="chatService">The service that answers the messages.</param>
    /// <param name="history">Keeps the conversations.</param>
    /// <param name="options">Decides whether conversations are kept.</param>
    /// <param name="timeProvider">The clock.</param>
    public ChatViewModel(
        IChatService chatService,
        ChatHistory history,
        LiveOptions<ChatOptions> options,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(options);

        _chatService = chatService;
        _history = history;
        _options = options;
        _timeProvider = timeProvider;

        Show(options.Value.SaveConversations && history.Conversations is [var latest, ..] ? latest : null);
        UpdateConversations();
    }

    /// <summary>Gets the messages in the order they are shown.</summary>
    public ObservableCollection<ChatMessage> Messages { get; } = [];

    /// <summary>Gets the stored conversations. The newest one is the first.</summary>
    public ObservableCollection<ConversationItem> Conversations { get; } = [];

    /// <summary>Gets the installed models. It only ever contains real model names.</summary>
    public ObservableCollection<string> Models { get; } = [];

    /// <summary>Gets or sets the text in the input box.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendMessageCommand))]
    public partial string InputText { get; set; } = string.Empty;

    /// <summary>Gets or sets the selected model; <c>null</c> means the configured default.</summary>
    [ObservableProperty]
    public partial string? SelectedModel { get; set; }

    /// <summary>Gets or sets a value indicating whether a reply is being generated.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSwitch))]
    [NotifyCanExecuteChangedFor(nameof(NewChatCommand))]
    public partial bool IsTyping { get; set; }

    /// <summary>Gets or sets what is happening while a reply is being generated.</summary>
    [ObservableProperty]
    public partial string ActivityText { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the chat service was reachable last time.</summary>
    [ObservableProperty]
    public partial bool IsOnline { get; set; }

    /// <summary>Gets or sets a value indicating whether connecting again could help.</summary>
    [ObservableProperty]
    public partial bool CanReconnect { get; set; }

    /// <summary>Gets or sets the connection status shown below the title.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = Strings.ChatConnecting;

    /// <summary>Gets or sets a value indicating whether there are stored conversations.</summary>
    [ObservableProperty]
    public partial bool HasConversations { get; set; }

    /// <summary>
    /// Gets a value indicating whether another conversation can be opened. During a reply, its
    /// text would end up in the wrong conversation.
    /// </summary>
    public bool CanSwitch => !IsTyping;

    /// <summary>Loads the installed models and preselects the configured one.</summary>
    [RelayCommand]
    public async Task LoadModelsAsync()
    {
        CanReconnect = false;
        StatusText = Strings.ChatConnecting;

        try
        {
            switch (await _chatService.GetAvailableModelsAsync(_lifetime.Token))
            {
                case InstalledModels(var names):
                    ShowModels(names);
                    break;
                case ServiceUnavailable:
                    SetStatus(isOnline: false);
                    break;
                case UnencryptedConnection failure:
                    Messages.Add(new ChatMessage { Text = Explain(failure), IsPartOfConversation = false });
                    SetStatus(isOnline: false);
                    break;
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window was closed while the models were loading.
        }
    }

    /// <summary>Opens a stored conversation. Does nothing while a reply is running.</summary>
    /// <param name="id">The conversation.</param>
    public void Open(Guid id)
    {
        if (CanSwitch && _history.Conversations.FirstOrDefault(item => item.Id == id) is { } conversation)
            Show(conversation);
    }

    /// <summary>Deletes a stored conversation. Does nothing while a reply is running.</summary>
    /// <param name="id">The conversation.</param>
    public void Delete(Guid id)
    {
        if (!CanSwitch)
            return;

        _history.Delete(id);
        UpdateConversations();

        if (id == _conversationId)
            Show(null);
    }

    /// <summary>Stops a running reply.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private static string? FindPreferredModel(IReadOnlyList<string> models, string preferred) =>
        models.FirstOrDefault(m => m.Equals(preferred, StringComparison.OrdinalIgnoreCase))
        ?? models.FirstOrDefault(m => m.Equals($"{preferred}:latest", StringComparison.OrdinalIgnoreCase))
        ?? (models.Count > 0 ? models[0] : null);

    // There is no default case on purpose: a new failure without a text does not compile.
    private static string Explain(ChatFailure failure) => failure switch
    {
        ServiceUnavailable => Strings.ChatUnavailable,
        ModelNotInstalled(var model) => Strings.ChatModelMissing(model),
        UnencryptedConnection(var host) => Strings.ChatUnencrypted(host),
        ReplyFailed => Strings.ChatReplyFailed,
        EmptyReply => Strings.ChatEmptyReply,
    };

    private bool CanSendMessage() => !string.IsNullOrWhiteSpace(InputText);

    [RelayCommand(CanExecute = nameof(CanSwitch))]
    private void NewChat() => Show(null);

    /// <summary>
    /// Sends the input and streams the reply. The generated command is disabled while this runs,
    /// so a second message cannot get mixed up with a reply that is still being written.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSendMessage), IncludeCancelCommand = true)]
    private async Task SendMessageAsync(CancellationToken cancellationToken)
    {
        Messages.Add(new ChatMessage { Text = InputText.Trim(), IsUser = true });
        InputText = string.Empty;

        List<ChatMessage> history = GetHistory();
        ChatMessage reply = new();
        Messages.Add(reply);
        ActivityText = Strings.ChatThinking;
        IsTyping = true;

        using CancellationTokenSource stop =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);

        try
        {
            StringBuilder text = new();
            await foreach (ChatUpdate update in _chatService.StreamReplyAsync(history, SelectedModel, stop.Token))
            {
                switch (update)
                {
                    case ReplyText(var part):
                        text.Append(part);
                        reply.Text = text.ToString();
                        break;
                    case ToolStarted(var name):
                        ActivityText = Strings.ChatUsesTool(name);
                        break;
                    case ChatFailure failure:
                        ShowFailure(reply, failure);
                        return;
                }
            }

            SetStatus(isOnline: true);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Text that has already arrived stays visible. An empty bubble would only confuse.
            if (reply.Text.Length == 0)
                Messages.Remove(reply);
        }
        finally
        {
            IsTyping = false;
            SaveConversation();
        }
    }

    /// <summary>
    /// Returns the newest messages, starting with a question. Cutting off at a fixed number alone
    /// could leave an answer at the beginning whose question is missing.
    /// </summary>
    private List<ChatMessage> GetHistory() =>
    [
        .. Messages
            .Where(message => message.IsPartOfConversation)
            .TakeLast(MaxHistoryMessages)
            .SkipWhile(message => !message.IsUser),
    ];

    private void Show(ChatConversation? conversation)
    {
        _conversationId = conversation?.Id ?? Guid.NewGuid();

        Messages.Clear();
        Messages.Add(new ChatMessage { Text = Strings.ChatGreeting, IsPartOfConversation = false });
        foreach (ChatEntry entry in conversation?.Entries ?? [])
            Messages.Add(new ChatMessage { Text = entry.Text, IsUser = entry.IsUser });
    }

    private void SaveConversation()
    {
        if (!_options.Value.SaveConversations)
            return;

        _history.Save(new ChatConversation(
            _conversationId,
            _timeProvider.GetUtcNow(),
            [
                .. Messages
                    .Where(message => message.IsPartOfConversation && message.Text.Length > 0)
                    .Select(message => new ChatEntry(message.IsUser, message.Text)),
            ]));
        UpdateConversations();
    }

    private void UpdateConversations()
    {
        Conversations.Clear();
        foreach (ChatConversation conversation in _history.Conversations)
        {
            string title = conversation.GetTitle();
            Conversations.Add(new ConversationItem(conversation.Id, title, Strings.DeleteItem(title)));
        }

        HasConversations = Conversations.Count > 0;
    }

    private void ShowModels(IReadOnlyList<string> names)
    {
        Models.Clear();
        foreach (string name in names)
            Models.Add(name);

        SelectedModel = FindPreferredModel(names, _chatService.DefaultModel);
        SetStatus(isOnline: true);

        if (names.Count == 0)
        {
            // Installing a model and connecting again solves this.
            StatusText = Strings.ChatNoModel;
            CanReconnect = true;
        }
    }

    private void ShowFailure(ChatMessage reply, ChatFailure failure)
    {
        if (reply.Text.Length == 0)
            Messages.Remove(reply);

        Messages.Add(new ChatMessage { Text = Explain(failure), IsPartOfConversation = false });

        // In all other cases, the service was reached.
        SetStatus(isOnline: failure is not (ServiceUnavailable or UnencryptedConnection));
    }

    private void SetStatus(bool isOnline)
    {
        IsOnline = isOnline;
        StatusText = isOnline ? Strings.ChatOnline : Strings.ChatOffline;

        // After a late start of Ollama, sending works but the models are still missing.
        CanReconnect = !isOnline || Models.Count == 0;
    }
}

/// <summary>A conversation as it is shown in the list.</summary>
/// <param name="Id">The conversation.</param>
/// <param name="Title">The title.</param>
/// <param name="DeleteText">The description of the delete button for screen readers.</param>
public sealed record ConversationItem(Guid Id, string Title, string DeleteText);
