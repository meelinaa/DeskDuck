using System.Runtime.CompilerServices;
using System.Threading.Channels;
using DeskDuck.Core.Features.Chat;

namespace DeskDuck.Core.UnitTests.Chat;

/// <summary>A chat service whose replies are controlled step by step by the test.</summary>
internal sealed class FakeChatService : IChatService
{
    private readonly Channel<string> _reply = Channel.CreateUnbounded<string>();

    public string DefaultModel { get; set; } = "llama3.2:latest";

    public IReadOnlyList<string> Models { get; set; } = [];

    public Exception? ModelError { get; set; }

    /// <summary>When set, loading the models only ends when it is canceled.</summary>
    public bool ModelsNeverArrive { get; set; }

    public List<(IReadOnlyList<string> History, string? Model)> Requests { get; } = [];

    public bool WasCanceled { get; private set; }

    public void SendChunk(string chunk) => _reply.Writer.TryWrite(chunk);

    public void CompleteReply(Exception? error = null) => _reply.Writer.TryComplete(error);

    public async Task<IReadOnlyList<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        if (ModelsNeverArrive)
            await Task.Delay(Timeout.Infinite, cancellationToken);

        return ModelError is null ? Models : throw ModelError;
    }

    public async IAsyncEnumerable<string> StreamReplyAsync(
        IReadOnlyList<ChatMessage> history,
        string? model,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Requests.Add(([.. history.Select(message => message.Text)], model));

        try
        {
            await foreach (string chunk in _reply.Reader.ReadAllAsync(cancellationToken))
                yield return chunk;
        }
        finally
        {
            WasCanceled = cancellationToken.IsCancellationRequested;
        }
    }
}
