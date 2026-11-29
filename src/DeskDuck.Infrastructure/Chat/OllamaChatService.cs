using System.Runtime.CompilerServices;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Chat;
using Microsoft.Extensions.Logging;
using OllamaSharp;
using OllamaSharp.Models;
using OllamaSharp.Models.Chat;

namespace DeskDuck.Infrastructure.Chat;

/// <summary>
/// Answers chat messages with a local Ollama model. It creates its client for each request, so
/// it has no shared state and always uses the current settings.
/// </summary>
internal sealed partial class OllamaChatService(
    LiveOptions<OllamaOptions> options,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger<OllamaChatService> logger) : IChatService
{
    /// <summary>
    /// The HTTP client for Ollama. It has no retries, because each one would make the model
    /// generate the whole reply again. It has no time limit, because loading a large model can
    /// take minutes. The user can stop a reply at any time.
    /// </summary>
    internal const string HttpClientName = "Ollama";

    /// <summary>The time limit for listing models, so an unreachable service is noticed quickly.</summary>
    internal static readonly TimeSpan ModelListTimeout = TimeSpan.FromSeconds(5);

    private const string UnavailableMessage =
        "Entschuldigung, ich kann mein Gehirn (Ollama) gerade nicht erreichen. Läuft Ollama, und ist das Modell installiert?";

    private const string EmptyReplyMessage = "Quack … Ich habe keine Antwort erhalten.";

    private readonly ILogger _logger = logger;

    /// <inheritdoc/>
    public string DefaultModel => options.Value.Model;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        using CancellationTokenSource timeout = new(ModelListTimeout, timeProvider);
        using CancellationTokenSource linked =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            using HttpClient httpClient = CreateHttpClient();
            using OllamaApiClient client = new(httpClient);
            IEnumerable<Model> models = await client.ListLocalModelsAsync(linked.Token);
            return [.. models.Select(model => model.Name)];
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogModelListFailed(ex);
            throw new ChatServiceException(UnavailableMessage, ex);
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<string> StreamReplyAsync(
        IReadOnlyList<ChatMessage> history,
        string? model,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        OllamaOptions current = options.Value;
        ChatRequest request = new()
        {
            Model = string.IsNullOrWhiteSpace(model) ? current.Model : model,
            Messages = CreateMessages(history, current.Prompt),
            Stream = true,
        };

        using HttpClient httpClient = CreateHttpClient();
        using OllamaApiClient client = new(httpClient);

        // "await using" ends the HTTP request when the caller stops reading early.
        await using IAsyncEnumerator<ChatResponseStream?> responses =
            client.ChatAsync(request, cancellationToken).GetAsyncEnumerator(cancellationToken);

        bool hasContent = false;
        while (await MoveNextAsync(responses, cancellationToken))
        {
            string? content = responses.Current?.Message?.Content;
            if (string.IsNullOrEmpty(content))
                continue;

            hasContent = true;
            yield return content;
        }

        if (!hasContent)
            throw new ChatServiceException(EmptyReplyMessage);
    }

    private static List<Message> CreateMessages(IReadOnlyList<ChatMessage> history, string prompt)
    {
        List<Message> messages = [];
        if (!string.IsNullOrWhiteSpace(prompt))
            messages.Add(new Message(ChatRole.System, prompt));

        messages.AddRange(history.Select(
            message => new Message(message.IsUser ? ChatRole.User : ChatRole.Assistant, message.Text)));

        return messages;
    }

    private HttpClient CreateHttpClient()
    {
        HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        client.BaseAddress = new Uri(options.Value.Url);
        return client;
    }

    private async Task<bool> MoveNextAsync(
        IAsyncEnumerator<ChatResponseStream?> responses,
        CancellationToken cancellationToken)
    {
        try
        {
            return await responses.MoveNextAsync();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogReplyFailed(ex);
            throw new ChatServiceException(UnavailableMessage, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Ollama models could not be loaded")]
    private partial void LogModelListFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The reply from Ollama failed")]
    private partial void LogReplyFailed(Exception exception);
}
