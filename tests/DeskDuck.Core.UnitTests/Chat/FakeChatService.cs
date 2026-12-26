using System.Runtime.CompilerServices;
using System.Threading.Channels;
using DeskDuck.Core.Features.Chat;

namespace DeskDuck.Core.UnitTests.Chat;

/// <summary>A chat service whose replies are controlled step by step by the test.</summary>
internal sealed class FakeChatService : IChatService
{
    private readonly Channel<ChatUpdate> _reply = Channel.CreateUnbounded<ChatUpdate>();

    public string DefaultModel { get; set; } = "llama3.2:latest";

    public IReadOnlyList<string> Models { get; set; } = [];

    public bool IsAvailable { get; set; } = true;

    /// <summary>When set, the models cannot be listed because the connection would not be encrypted.</summary>
    public UnencryptedConnection? Refused { get; set; }

    /// <summary>When set, loading the models only ends when it is canceled.</summary>
    public bool ModelsNeverArrive { get; set; }

    public List<(IReadOnlyList<string> History, string? Model)> Requests { get; } = [];

    public bool WasCanceled { get; private set; }

    public void SendChunk(string chunk) => _reply.Writer.TryWrite(new ReplyText(chunk));

    public void StartTool(string name) => _reply.Writer.TryWrite(new ToolStarted(name));

    public void CompleteReply() => _reply.Writer.TryComplete();

    public void FailReply(ChatFailure failure) => _reply.Writer.TryWrite(failure);

    public async Task<ModelListResult> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        if (ModelsNeverArrive)
            await Task.Delay(Timeout.Infinite, cancellationToken);

        if (Refused is not null)
            return Refused;

        return IsAvailable ? new InstalledModels(Models) : new ServiceUnavailable();
    }

    public async IAsyncEnumerable<ChatUpdate> StreamReplyAsync(
        IReadOnlyList<ChatMessage> history,
        string? model,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Requests.Add(([.. history.Select(message => message.Text)], model));

        try
        {
            await foreach (ChatUpdate update in _reply.Reader.ReadAllAsync(cancellationToken))
                yield return update;
        }
        finally
        {
            WasCanceled = cancellationToken.IsCancellationRequested;
        }
    }
}
