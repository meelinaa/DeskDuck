using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Logging;
using OllamaSharp;
using OllamaSharp.Models;
using OllamaSharp.Models.Chat;
using OllamaSharp.Models.Exceptions;

namespace DeskDuck.Infrastructure.Chat;

/// <summary>
/// Answers chat messages with a local Ollama model. It creates its client for each request, so
/// it has no shared state and always uses the current settings.
/// </summary>
internal sealed partial class OllamaChatService(
    LiveOptions<OllamaOptions> options,
    LiveOptions<ChatOptions> chatOptions,
    IEnumerable<IChatTool> tools,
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

    /// <summary>
    /// How often the model can ask for values in one reply. Then it has to answer. Small models
    /// could otherwise ask for the same value forever.
    /// </summary>
    internal const int MaxToolRounds = 3;

    /// <summary>The most different tool calls that are run for one request of the model.</summary>
    internal const int MaxToolCallsPerRequest = 3;

    /// <summary>The time limit for listing models, so an unreachable service is noticed quickly.</summary>
    internal static readonly TimeSpan ModelListTimeout = TimeSpan.FromSeconds(5);

    private readonly ILogger _logger = logger;
    private readonly IChatTool[] _tools = [.. tools];

    /// <inheritdoc/>
    public string DefaultModel => options.Value.Model;

    /// <inheritdoc/>
    public async Task<ModelListResult> GetAvailableModelsAsync(CancellationToken cancellationToken = default)
    {
        if (FindUnencryptedConnection(options.Value) is { } refused)
            return refused;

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
        if (FindUnencryptedConnection(current) is { } refused)
        {
            yield return refused;
            yield break;
        }

        string usedModel = string.IsNullOrWhiteSpace(model) ? current.Model : model;
        List<Message> messages = CreateMessages(history, current.Prompt ?? Strings.ChatPrompt);
        IChatTool[] offered = chatOptions.Value.UseTools ? FindRelevantTools(history) : [];
        int toolRounds = offered.Length > 0 ? MaxToolRounds : 0;
        bool hasContent = false;

        using HttpClient httpClient = CreateHttpClient();
        using OllamaApiClient client = new(httpClient);

    requests:
        while (true)
        {
            ChatRequest request = new()
            {
                Model = usedModel,
                Messages = messages,
                Stream = true,
                Tools = toolRounds > 0 ? [.. offered.Select(Describe)] : null,
            };

            StringBuilder text = new();
            List<Message.ToolCall> calls = [];
            bool isComplete = false;

            // "await using" ends the HTTP request when the caller stops reading early.
            await using IAsyncEnumerator<ChatResponseStream?> responses =
                client.ChatAsync(request, cancellationToken).GetAsyncEnumerator(cancellationToken);

            while (true)
            {
                (bool hasNext, Exception? error) = await MoveNextAsync(responses, cancellationToken);

                if (error is ModelDoesNotSupportToolsException && toolRounds > 0)
                {
                    // The model can still answer, only without asking for values.
                    LogToolsNotSupported(usedModel);
                    toolRounds = 0;
                    continue requests;
                }

                if (error is not null)
                {
                    LogReplyFailed(error);
                    yield return ToFailure(error, usedModel);
                    yield break;
                }

                if (!hasNext)
                    break;

                ChatResponseStream? response = responses.Current;
                isComplete |= response?.Done == true;
                calls.AddRange(response?.Message?.ToolCalls ?? []);

                string? content = response?.Message?.Content;
                if (!string.IsNullOrEmpty(content))
                {
                    hasContent = true;
                    text.Append(content);
                    yield return new ReplyText(content);
                }
            }

            // If a problem occurs during the reply, Ollama only sends an error text. The library
            // ignores it, so without this check a reply that was cut off would look complete.
            if (!isComplete)
            {
                LogReplyIncomplete(usedModel);
                yield return new ReplyFailed();
                yield break;
            }

            if (calls.Count == 0 || toolRounds == 0)
                break;

            // The model needs its own question and the answers for the next request.
            toolRounds--;
            messages.Add(new Message(ChatRole.Assistant, text.ToString()) { ToolCalls = calls });

            // Small models like to ask for the same value several times, and each call can be a
            // request to another service. Previously every call was run. Every call still gets an
            // answer, so the model can match them.
            Dictionary<string, string> results = [];
            foreach (Message.ToolCall call in calls)
            {
                string key = Identify(call);
                if (!results.TryGetValue(key, out string? result))
                {
                    if (results.Count < MaxToolCallsPerRequest)
                    {
                        IChatTool? tool = Array.Find(offered, tool => tool.Name == call.Function?.Name);
                        if (tool is not null)
                            yield return new ToolStarted(tool.DisplayName);

                        result = await RunAsync(tool, call, cancellationToken);
                        results[key] = result;
                    }
                    else
                    {
                        result = "This tool was not run, because the limit of tool calls for one answer was reached.";
                    }
                }

                messages.Add(new Message(ChatRole.Tool, result) { ToolName = call.Function?.Name });
            }
        }

        if (!hasContent)
            yield return new EmptyReply();
    }

    /// <summary>
    /// Refuses http to another computer, like the connection to RabbitMQ. Previously questions,
    /// answers and the values of the tools crossed the network as plain text.
    /// </summary>
    private UnencryptedConnection? FindUnencryptedConnection(OllamaOptions current)
    {
        if (current.IsConnectionAllowed())
            return null;

        LogUnencryptedConnection(current.GetHost());
        return new UnencryptedConnection(current.GetHost());
    }

    /// <summary>Describes a call by its tool and its arguments, so the same call is recognized.</summary>
    private static string Identify(Message.ToolCall call) =>
        string.Join(
            '\n',
            (call.Function?.Arguments ?? new Dictionary<string, object?>()!)
                .OrderBy(argument => argument.Key, StringComparer.Ordinal)
                .Select(argument => $"{argument.Key}={argument.Value}")
                .Prepend(call.Function?.Name ?? string.Empty));

    private static ChatFailure ToFailure(Exception exception, string model) => exception switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => new ModelNotInstalled(model),
        HttpRequestException { StatusCode: null } => new ServiceUnavailable(),
        _ => new ReplyFailed(),
    };

    private static Tool Describe(IChatTool tool) => new()
    {
        Type = "function",
        Function = new Function
        {
            Name = tool.Name,
            Description = tool.Description,
            Parameters = new Parameters
            {
                Type = "object",
                Properties = tool.Parameters.ToDictionary(
                    parameter => parameter.Name,
                    parameter => new Property { Type = "string", Description = parameter.Description }),
                Required = [],
            },
        },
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

    /// <summary>
    /// Only the last question counts. With the one before it, "And in Paris?" would also work. But
    /// small models then used the tools for unrelated questions, for example for a joke.
    /// </summary>
    private IChatTool[] FindRelevantTools(IReadOnlyList<ChatMessage> history)
    {
        string question = history.LastOrDefault(message => message.IsUser)?.Text ?? string.Empty;
        return Array.FindAll(_tools, tool => tool.IsRelevant(question));
    }

    private async Task<string> RunAsync(
        IChatTool? tool,
        Message.ToolCall call,
        CancellationToken cancellationToken)
    {
        if (tool is null)
            return "This tool does not exist.";

        try
        {
            Dictionary<string, string> arguments = (call.Function?.Arguments ?? new Dictionary<string, object?>()!)
                .Where(argument => argument.Value is not null)
                .ToDictionary(argument => argument.Key, argument => argument.Value!.ToString() ?? string.Empty);

            return await tool.RunAsync(arguments, cancellationToken);
        }
#pragma warning disable CA1031 // The model can still answer without this value. The log has the details.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogToolFailed(ex, tool.Name);
            return "This value could not be read.";
        }
    }

    private HttpClient CreateHttpClient()
    {
        HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        client.BaseAddress = new Uri(options.Value.Url);
        return client;
    }

    /// <summary>Reads the next part. This is separate because <c>yield</c> is not allowed in a catch block.</summary>
    private static async Task<(bool HasNext, Exception? Error)> MoveNextAsync(
        IAsyncEnumerator<ChatResponseStream?> responses,
        CancellationToken cancellationToken)
    {
        try
        {
            return (await responses.MoveNextAsync(), null);
        }
#pragma warning disable CA1031 // Every problem is reported to the user as a failure.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            return (false, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused to send the chat to {Host} without encryption")]
    private partial void LogUnencryptedConnection(string host);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Ollama models could not be loaded")]
    private partial void LogModelListFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The reply from Ollama failed")]
    private partial void LogReplyFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The reply from {Model} ended before it was complete")]
    private partial void LogReplyIncomplete(string model);

    [LoggerMessage(Level = LogLevel.Information, Message = "The model {Model} cannot ask for values; it answers without them")]
    private partial void LogToolsNotSupported(string model);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The model asked for {Tool}, but reading the value failed")]
    private partial void LogToolFailed(Exception exception, string tool);
}
