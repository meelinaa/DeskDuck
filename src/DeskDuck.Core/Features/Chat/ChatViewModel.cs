using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DeskDuck.Core.Features.Chat;

/// <summary>
/// View model of the chat window: messages, model selection, connection status and sending.
/// Dispose it when the window closes, which also stops a reply that is still running.
/// </summary>
public sealed partial class ChatViewModel : ObservableObject, IDisposable
{
    /// <summary>
    /// How many messages the model gets to see. Without a limit, every request of a long chat
    /// would be slower than the one before.
    /// </summary>
    internal const int MaxHistoryMessages = 20;

    private const string Greeting =
        "Quack! Hallo, ich bin dein DeskDuck KI-Assistent. Wie kann ich dir heute helfen?";

    private readonly IChatService _chatService;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatViewModel"/> class with a greeting.
    /// </summary>
    /// <param name="chatService">The service that answers the messages.</param>
    public ChatViewModel(IChatService chatService)
    {
        _chatService = chatService;
        Messages.Add(new ChatMessage { Text = Greeting, IsPartOfConversation = false });
    }

    /// <summary>Gets the messages in the order they are shown.</summary>
    public ObservableCollection<ChatMessage> Messages { get; } = [];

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
    public partial bool IsTyping { get; set; }

    /// <summary>Gets or sets a value indicating whether the chat service was reachable last time.</summary>
    [ObservableProperty]
    public partial bool IsOnline { get; set; }

    /// <summary>Gets or sets the connection status shown below the title.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = "Verbinde …";

    /// <summary>Loads the installed models and preselects the configured one.</summary>
    public async Task LoadModelsAsync()
    {
        try
        {
            IReadOnlyList<string> models = await _chatService.GetAvailableModelsAsync(_lifetime.Token);

            Models.Clear();
            foreach (string model in models)
                Models.Add(model);

            SelectedModel = FindPreferredModel(models, _chatService.DefaultModel);
            SetStatus(isOnline: true, models.Count > 0 ? "Online" : "Kein Modell installiert");
        }
        catch (ChatServiceException)
        {
            SetStatus(isOnline: false, "Offline – läuft Ollama?");
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window was closed while the models were loading.
        }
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

    private bool CanSendMessage() => !string.IsNullOrWhiteSpace(InputText);

    /// <summary>
    /// Sends the input and streams the reply. The generated command is disabled while this runs,
    /// so a second message cannot get mixed up with a reply that is still being written.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSendMessage), IncludeCancelCommand = true)]
    private async Task SendMessageAsync(CancellationToken cancellationToken)
    {
        Messages.Add(new ChatMessage { Text = InputText.Trim(), IsUser = true });
        InputText = string.Empty;

        List<ChatMessage> history =
            [.. Messages.Where(m => m.IsPartOfConversation).TakeLast(MaxHistoryMessages)];

        ChatMessage reply = new();
        Messages.Add(reply);
        IsTyping = true;

        using CancellationTokenSource stop =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);

        try
        {
            StringBuilder text = new();
            await foreach (string chunk in _chatService.StreamReplyAsync(history, SelectedModel, stop.Token))
            {
                text.Append(chunk);
                reply.Text = text.ToString();
            }

            SetStatus(isOnline: true, "Online");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Text that has already arrived stays visible. An empty bubble would only confuse.
            if (reply.Text.Length == 0)
                Messages.Remove(reply);
        }
        catch (ChatServiceException ex)
        {
            ShowError(reply, ex.Message);
        }
        finally
        {
            IsTyping = false;
        }
    }

    private void ShowError(ChatMessage reply, string error)
    {
        if (reply.Text.Length == 0)
            Messages.Remove(reply);

        Messages.Add(new ChatMessage { Text = error, IsPartOfConversation = false });
    }

    private void SetStatus(bool isOnline, string text)
    {
        IsOnline = isOnline;
        StatusText = text;
    }
}
