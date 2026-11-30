using System.Net;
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

    private readonly ILogger _logger = logger;

    /// <inheritdoc/>
    public string DefaultModel => options.Value.Model;

    /// <inheritdoc/>
    public async Task<ModelListResult> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        using CancellationTokenSource timeout = new(ModelListTimeout, timeProvider);
        using CancellationTokenSource linked =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            using HttpClient httpClient = CreateHttpClient();
            using OllamaApiClient client = new(httpClient);
            IEnumerable<Model> models = await client.ListLocalModelsAsync(linked.Token);
            return new InstalledModels([.. models.Select(model => model.Name)]);
        }
#pragma warning disable CA1031 // Whatever the reason, the models are not available. The log has the details.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogModelListFailed(ex);
            return new ServiceUnavailable();
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatUpdate> StreamReplyAsync(
        IReadOnlyList<ChatMessage> history,
        string? model,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        OllamaOptions current = options.Value;
        string usedModel = string.IsNullOrWhiteSpace(model) ? current.Model : model;
        ChatRequest request = new()
        {
            Model = usedModel,
            Messages = CreateMessages(history, current.Prompt),
            Stream = true,
        };

        using HttpClient httpClient = CreateHttpClient();
        using OllamaApiClient client = new(httpClient);

        // "await using" ends the HTTP request when the caller stops reading early.
        await using IAsyncEnumerator<ChatResponseStream?> responses =
            client.ChatAsync(request, cancellationToken).GetAsyncEnumerator(cancellationToken);

        bool hasContent = false;
        bool isComplete = false;
        while (true)
        {
            (bool hasNext, ChatFailure? failure) = await MoveNextAsync(responses, usedModel, cancellationToken);
            if (failure is not null)
            {
                yield return failure;
                yield break;
            }

            if (!hasNext)
                break;

            ChatResponseStream? response = responses.Current;
            isComplete |= response?.Done == true;

            string? content = response?.Message?.Content;
            if (!string.IsNullOrEmpty(content))
            {
                hasContent = true;
                yield return new ReplyText(content);
            }
        }

        // If a problem occurs during the reply, Ollama only sends an error text. The library
        // ignores it, so without this check a reply that was cut off would look complete.
        if (!isComplete)
        {
            LogReplyIncomplete(usedModel);
            yield return new ReplyFailed();
        }
        else if (!hasContent)
        {
            yield return new EmptyReply();
        }
    }

    private static ChatFailure ToFailure(Exception exception, string model) => exception switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => new ModelNotInstalled(model),
        HttpRequestException { StatusCode: null } => new ServiceUnavailable(),
        _ => new ReplyFailed(),
    };

    private static List<Message> CreateMessages(IReadOnlyList<ChatMessage> history, string prompt)
    {
        List<Message> messages = [with(capacity: history.Count + 1)];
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

    /// <summary>Reads the next part. This is separate because <c>yield</c> is not allowed in a catch block.</summary>
    private async Task<(bool HasNext, ChatFailure? Failure)> MoveNextAsync(
        IAsyncEnumerator<ChatResponseStream?> responses,
        string model,
        CancellationToken cancellationToken)
    {
        try
        {
            return (await responses.MoveNextAsync(), null);
        }
#pragma warning disable CA1031 // Every problem is reported to the user as a failure. The log has the details.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogReplyFailed(ex);
            return (false, ToFailure(ex, model));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Ollama models could not be loaded")]
    private partial void LogModelListFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The reply from Ollama failed")]
    private partial void LogReplyFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The reply from {Model} ended before it was complete")]
    private partial void LogReplyIncomplete(string model);
}
