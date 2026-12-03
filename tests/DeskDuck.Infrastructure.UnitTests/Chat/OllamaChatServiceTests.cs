using System.Net;
using System.Text.Json.Nodes;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Localization;
using DeskDuck.Infrastructure.Chat;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Infrastructure.UnitTests.Chat;

public sealed class OllamaChatServiceTests : IDisposable
{
    private const string TwoPartReply = """
        {"model":"m","created_at":"2026-01-01T00:00:00Z","message":{"role":"assistant","content":"Quack "},"done":false}
        {"model":"m","created_at":"2026-01-01T00:00:00Z","message":{"role":"assistant","content":"quack!"},"done":false}
        {"model":"m","created_at":"2026-01-01T00:00:00Z","message":{"role":"assistant","content":""},"done":true}
        """;

    private static readonly IReadOnlyList<ChatMessage> History =
    [
        new() { Text = "Hallo", IsUser = true },
        new() { Text = "Quack" },
        new() { Text = "Wie geht es dir?", IsUser = true },
    ];

    private readonly FakeTimeProvider _time = new();
    private readonly TestOptionsMonitor<OllamaOptions> _monitor =
        new(new OllamaOptions
        {
            Url = "http://ollama.local:1234",
            AllowUnencryptedNetwork = true,
            Model = "default-model",
            Prompt = "Du bist eine Ente.",
        });

    private readonly TestOptionsMonitor<ChatOptions> _chatMonitor = new(new ChatOptions());
    private readonly ListLogger<OllamaChatService> _logger = new();
    private readonly FakeTool _tool = new();
    private readonly LiveOptions<OllamaOptions> _options;
    private readonly LiveOptions<ChatOptions> _chatOptions;

    public OllamaChatServiceTests()
    {
        _options = _monitor.ToLiveOptions();
        _chatOptions = _chatMonitor.ToLiveOptions();
    }

    public void Dispose()
    {
        _options.Dispose();
        _chatOptions.Dispose();
    }

    [Fact]
    public async Task Reply_IsStreamedInParts()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);

        Assert.Equal(
            [new ReplyText("Quack "), new ReplyText("quack!")],
            await ReadReplyAsync(handler));
    }

    [Fact]
    public async Task Request_ContainsThePromptAndTheWholeConversation()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);

        await ReadReplyAsync(handler);

        string body = Assert.Single(handler.Bodies);
        int[] positions =
        [
            body.IndexOf("Du bist eine Ente.", StringComparison.Ordinal),
            body.IndexOf("Hallo", StringComparison.Ordinal),
            body.IndexOf("Quack", StringComparison.Ordinal),
            body.IndexOf("Wie geht es dir?", StringComparison.Ordinal),
        ];
        Assert.DoesNotContain(-1, positions);
        Assert.Equal(positions.Order(), positions);
        Assert.Contains("\"system\"", body, StringComparison.Ordinal);
    }

    // With a German prompt, small models also answered English questions in German.
    [Fact]
    public async Task Request_WithoutOwnPrompt_UsesTheOneInTheLanguageOfTheApp()
    {
        _monitor.Reload(_options.Value with { Prompt = null });
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);

        await ReadReplyAsync(handler);

        JsonNode first = JsonNode.Parse(Assert.Single(handler.Bodies))!["messages"]![0]!;
        Assert.Equal(("system", Strings.ChatPrompt), ((string?)first["role"], (string?)first["content"]));
        Assert.StartsWith("Du bist DeskDuck", Strings.ChatPrompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Request_WithAnEmptyPrompt_HasNoSystemMessage()
    {
        _monitor.Reload(_options.Value with { Prompt = "" });
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);

        await ReadReplyAsync(handler);

        Assert.DoesNotContain("\"system\"", Assert.Single(handler.Bodies), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("selected-model", "selected-model")]
    [InlineData(null, "default-model")]
    [InlineData("", "default-model")]
    public async Task Request_UsesTheSelectedOrTheDefaultModel(string? selected, string expected)
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);

        await ReadReplyAsync(handler, selected);

        Assert.Contains($"\"model\":\"{expected}\"", Assert.Single(handler.Bodies), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangedSettings_ApplyToTheNextRequest()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);
        OllamaChatService service = Create(handler);
        await ReadReplyAsync(service);

        _monitor.Reload(_options.Value with { Url = "http://other.local", Model = "new-model" });
        await ReadReplyAsync(service);

        Assert.Equal("new-model", service.DefaultModel);
        Assert.Equal(["ollama.local", "other.local"], handler.Addresses.Select(address => address.Host));
    }

    // Previously questions, answers and the values of the tools crossed the network as plain text.
    [Fact]
    public async Task UnencryptedConnectionToAnotherComputer_IsRefused()
    {
        _monitor.Reload(_options.Value with { Url = "http://192.168.1.5:11434", AllowUnencryptedNetwork = false });
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);
        OllamaChatService service = Create(handler);

        Assert.Equal([new UnencryptedConnection("192.168.1.5")], await ReadReplyAsync(service));
        Assert.True(await service.GetAvailableModelsAsync() is UnencryptedConnection("192.168.1.5"));

        Assert.Empty(handler.Addresses);
        Assert.Equal(2, _logger.Count(LogLevel.Warning));
    }

    [Theory]
    [InlineData("http://localhost:11434", false)]
    [InlineData("http://127.0.0.1:11434", false)]
    [InlineData("http://[::1]:11434", false)]
    [InlineData("https://ollama.example.com", false)]
    [InlineData("http://192.168.1.5:11434", true)]
    [InlineData("http://ollama.example.com", true)]
    public void OnlyHttpToAnotherComputer_NeedsPermission(string url, bool needsPermission)
    {
        Assert.Equal(!needsPermission, new OllamaOptions { Url = url }.IsConnectionAllowed());
        Assert.True(new OllamaOptions { Url = url, AllowUnencryptedNetwork = true }.IsConnectionAllowed());
    }

    [Fact]
    public async Task Tool_IsRunAndItsValueIsSentToTheModel()
    {
        using StubHttpMessageHandler handler = AnswerInTurn(CallTool("get_test", """{"city":"Köln","days":3,"unit":null}"""), TwoPartReply);

        Assert.Equal(
            [new ToolStarted("Testwert"), new ReplyText("Quack "), new ReplyText("quack!")],
            await ReadReplyAsync(handler));

        Assert.Equal(["city=Köln, days=3"], _tool.Calls);
        Assert.Equal(2, handler.Bodies.Count);
        JsonNode[] messages = [.. JsonNode.Parse(handler.Bodies[1])!["messages"]!.AsArray().OfType<JsonNode>()];
        Assert.Equal("get_test", (string?)messages[^2]["tool_calls"]![0]!["function"]!["name"]);
        Assert.Equal(("tool", "The value is 42."), ((string?)messages[^1]["role"], (string?)messages[^1]["content"]));
    }

    // Small models like to ask for the same value several times, and each call can be a request to
    // another service.
    [Fact]
    public async Task SameToolCall_IsOnlyRunOnce()
    {
        using StubHttpMessageHandler handler = AnswerInTurn(
            CallTestTool("""{"city":"Köln"}""", """{"city":"Köln"}"""), TwoPartReply);

        Assert.Equal(
            [new ToolStarted("Testwert"), new ReplyText("Quack "), new ReplyText("quack!")],
            await ReadReplyAsync(handler));

        Assert.Equal(["city=Köln"], _tool.Calls);
        Assert.Equal(["The value is 42.", "The value is 42."], ToolAnswers(handler.Bodies[1]));
    }

    // Previously there was no limit within one round.
    [Fact]
    public async Task ToolCalls_AreLimitedForOneRequest()
    {
        string[] cities = ["""{"city":"A"}""", """{"city":"B"}""", """{"city":"C"}""", """{"city":"D"}""", """{"city":"E"}"""];
        using StubHttpMessageHandler handler = AnswerInTurn(CallTestTool(cities), TwoPartReply);

        await ReadReplyAsync(handler);

        Assert.Equal(["city=A", "city=B", "city=C"], _tool.Calls);
        string[] answers = ToolAnswers(handler.Bodies[1]);
        Assert.Equal(cities.Length, answers.Length);
        Assert.All(answers[OllamaChatService.MaxToolCallsPerRequest..], answer => Assert.Contains("limit", answer, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Request_DescribesTheTools()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);

        await ReadReplyAsync(handler);

        JsonNode function = JsonNode.Parse(Assert.Single(handler.Bodies))!["tools"]![0]!["function"]!;
        Assert.Equal("get_test", (string?)function["name"]);
        Assert.Equal("Returns a test value.", (string?)function["description"]);
        Assert.Equal("string", (string?)function["parameters"]!["properties"]!["city"]!["type"]);
    }

    [Fact]
    public async Task WhenToolsAreTurnedOff_TheModelDoesNotKnowThem()
    {
        _chatMonitor.Reload(new ChatOptions { UseTools = false });
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);

        await ReadReplyAsync(handler);

        Assert.DoesNotContain("get_test", Assert.Single(handler.Bodies), StringComparison.Ordinal);
    }

    // Small models use every tool they know. Asked for the capital of France, llama3.2 wanted to
    // request the weather there and answered with the raw request.
    [Theory]
    [InlineData("What is the capital of France?", false)]
    [InlineData("test: how warm is it?", true)]
    [InlineData("test: how warm is it?|Tell me a joke.", false)]
    [InlineData("Tell me a joke.|test: how warm is it?", true)]
    public async Task Request_OnlyContainsToolsThatFitTheLastQuestion(string questions, bool hasTools)
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);
        List<ChatMessage> history = [];
        foreach (string question in questions.Split('|'))
        {
            history.Add(new ChatMessage { Text = question, IsUser = true });
            history.Add(new ChatMessage { Text = "An answer about the test." });
        }

        await foreach (ChatUpdate update in Create(handler).StreamReplyAsync(history, null))
            Assert.NotNull(update.Value);

        Assert.Equal(
            hasTools, Assert.Single(handler.Bodies).Contains("get_test", StringComparison.Ordinal));
    }

    // Small models could ask for the same value forever.
    [Fact]
    public async Task ModelThatOnlyAsksForValues_IsStopped()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(CallTool("get_test"));

        List<object?> updates = await ReadReplyAsync(handler);

        Assert.Equal(OllamaChatService.MaxToolRounds, _tool.Calls.Count);
        Assert.Equal(OllamaChatService.MaxToolRounds + 1, handler.Bodies.Count);
        Assert.Equal(new EmptyReply(), updates[^1]);

        // The last request does not offer the tools anymore, so the model has to answer.
        Assert.NotNull(JsonNode.Parse(handler.Bodies[^2])!["tools"]);
        Assert.Null(JsonNode.Parse(handler.Bodies[^1])!["tools"]);
    }

    [Fact]
    public async Task ModelWithoutToolSupport_AnswersWithoutTools()
    {
        int requests = 0;
        using StubHttpMessageHandler handler = new((_, _) => Task.FromResult(requests++ == 0
            ? CreateResponse("""{"error":"registry.ollama.ai/library/m:latest does not support tools"}""", HttpStatusCode.BadRequest)
            : CreateResponse(TwoPartReply)));

        Assert.Equal([new ReplyText("Quack "), new ReplyText("quack!")], await ReadReplyAsync(handler));

        Assert.Contains("get_test", handler.Bodies[0], StringComparison.Ordinal);
        Assert.DoesNotContain("get_test", handler.Bodies[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownTool_IsExplainedToTheModel()
    {
        using StubHttpMessageHandler handler = AnswerInTurn(CallTool("delete_everything"), TwoPartReply);

        Assert.Equal([new ReplyText("Quack "), new ReplyText("quack!")], await ReadReplyAsync(handler));

        Assert.Empty(_tool.Calls);
        Assert.Contains("This tool does not exist.", handler.Bodies[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolThatFails_DoesNotEndTheReply()
    {
        _tool.Error = new HttpRequestException("internal details");
        using StubHttpMessageHandler handler = AnswerInTurn(CallTool("get_test"), TwoPartReply);

        Assert.Equal(new ReplyText("quack!"), (await ReadReplyAsync(handler))[^1]);

        Assert.Contains("This value could not be read.", handler.Bodies[1], StringComparison.Ordinal);
        Assert.DoesNotContain("internal details", handler.Bodies[1], StringComparison.Ordinal);
        Assert.Equal(1, _logger.Count(LogLevel.Warning));
    }

    [Fact]
    public async Task Reply_WithoutText_IsAFailure()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(
            """{"model":"m","created_at":"2026-01-01T00:00:00Z","done":true}""");

        Assert.Equal([new EmptyReply()], await ReadReplyAsync(handler));
    }

    [Fact]
    public async Task Reply_WhenOllamaIsNotRunning_IsAFailure()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.Throwing(new HttpRequestException("connection refused"));

        Assert.Equal([new ServiceUnavailable()], await ReadReplyAsync(handler));
    }

    [Fact]
    public async Task Reply_WhenTheModelIsMissing_NamesTheModel()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(
            """{"error":"model 'my-model' not found"}""", HttpStatusCode.NotFound);

        Assert.Equal([new ModelNotInstalled("my-model")], await ReadReplyAsync(handler, "my-model"));
    }

    [Theory]
    [InlineData("""{"error":"model requires more system memory"}""", HttpStatusCode.InternalServerError)]
    [InlineData("""{"error":"invalid request"}""", HttpStatusCode.BadRequest)]
    [InlineData("not json", HttpStatusCode.OK)]
    public async Task Reply_WhenOllamaReportsAProblem_IsAFailure(string body, HttpStatusCode status)
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(body, status);

        Assert.Equal([new ReplyFailed()], await ReadReplyAsync(handler));
    }

    // Previously a reply that was cut off by a problem looked complete.
    [Theory]
    [InlineData("""{"error":"out of memory"}""")]
    [InlineData("")]
    public async Task Reply_ThatEndsEarly_IsAFailureAfterItsText(string lastLine)
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(
            $$"""
            {"model":"m","created_at":"2026-01-01T00:00:00Z","message":{"role":"assistant","content":"Es war"},"done":false}
            {{lastLine}}
            """);

        Assert.Equal([new ReplyText("Es war"), new ReplyFailed()], await ReadReplyAsync(handler));
    }

    [Fact]
    public async Task Reply_WhenCanceled_IsNotReportedAsAnError()
    {
        using CancellationTokenSource cancellation = new();
        using StubHttpMessageHandler handler = new(async (_, token) =>
        {
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
            return new HttpResponseMessage();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ReadReplyAsync(Create(handler), cancellationToken: cancellation.Token));
    }

    // Previously the response stayed open in the background when reading stopped early.
    [Fact]
    public async Task Reply_WhenReadingStopsEarly_ClosesTheResponse()
    {
        using TrackingStream stream = new(System.Text.Encoding.UTF8.GetBytes(TwoPartReply));
        using StubHttpMessageHandler handler = new((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) }));

        await using (IAsyncEnumerator<ChatUpdate> reply =
            Create(handler).StreamReplyAsync(History, null).GetAsyncEnumerator())
        {
            Assert.True(await reply.MoveNextAsync());
            Assert.False(stream.IsDisposed);
        }

        Assert.True(stream.IsDisposed);
    }

    [Fact]
    public async Task Models_AreListedByName()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(
            """{"models":[{"name":"llama3.2:latest"},{"name":"mistral:latest"}]}""");

        ModelListResult result = await Create(handler).GetAvailableModelsAsync();
        Assert.Equal(["llama3.2:latest", "mistral:latest"], Assert.IsType<InstalledModels>(result.Value).Names);
    }

    [Fact]
    public async Task Models_WhenOllamaIsNotRunning_AreAFailure()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.Throwing(new HttpRequestException("connection refused"));

        Assert.True(await Create(handler).GetAvailableModelsAsync() is ServiceUnavailable);
    }

    [Fact]
    public async Task Models_WhenOllamaDoesNotAnswer_EndAfterTheTimeLimit()
    {
        TaskCompletionSource started = new();
        using StubHttpMessageHandler handler = new(async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage();
        });

        Task<ModelListResult> loading = Create(handler).GetAvailableModelsAsync();
        await started.Task.WaitAsync(Wait.Timeout);
        _time.Advance(OllamaChatService.ModelListTimeout);

        Assert.True(await loading.WaitAsync(Wait.Timeout) is ServiceUnavailable);
    }

    /// <summary>Returns the contents of the updates, because a union itself has no value equality.</summary>
    private static async Task<List<object?>> ReadReplyAsync(
        OllamaChatService service,
        string? model = null,
        CancellationToken cancellationToken = default)
    {
        List<object?> updates = [];
        await foreach (ChatUpdate update in service.StreamReplyAsync(History, model, cancellationToken))
            updates.Add(update.Value);

        return updates;
    }

    private Task<List<object?>> ReadReplyAsync(HttpMessageHandler handler, string? model = null) =>
        ReadReplyAsync(Create(handler), model);

    private OllamaChatService Create(HttpMessageHandler handler) =>
        new(_options, _chatOptions, [_tool], new StubHttpClientFactory(handler), _time, _logger);

    private static string CallTool(string name, string arguments = "{}") =>
        $$$"""
        {"model":"m","created_at":"2026-01-01T00:00:00Z","message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"{{{name}}}","arguments":{{{arguments}}}}}]},"done":false}
        {"model":"m","created_at":"2026-01-01T00:00:00Z","message":{"role":"assistant","content":""},"done":true}
        """;

    private static string CallTestTool(params string[] arguments)
    {
        string calls = string.Join(',', arguments.Select(argument => $$$"""{"function":{"name":"get_test","arguments":{{{argument}}}}}"""));
        return $$$"""
            {"model":"m","created_at":"2026-01-01T00:00:00Z","message":{"role":"assistant","content":"","tool_calls":[{{{calls}}}]},"done":false}
            {"model":"m","created_at":"2026-01-01T00:00:00Z","message":{"role":"assistant","content":""},"done":true}
            """;
    }

    private static string[] ToolAnswers(string body) =>
    [
        .. JsonNode.Parse(body)!["messages"]!.AsArray()
            .Where(message => (string?)message!["role"] == "tool")
            .Select(message => (string)message!["content"]!),
    ];

    private static StubHttpMessageHandler AnswerInTurn(params string[] answers)
    {
        Queue<string> remaining = new(answers);
        return new StubHttpMessageHandler((_, _) => Task.FromResult(CreateResponse(remaining.Dequeue())));
    }

    private static HttpResponseMessage CreateResponse(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private sealed class FakeTool : IChatTool
    {
        public List<string> Calls { get; } = [];

        public Exception? Error { get; set; }

        public string Name => "get_test";

        public string Description => "Returns a test value.";

        public IReadOnlyList<ChatToolParameter> Parameters => [new("city", "The city.")];

        public string DisplayName => "Testwert";

        public bool IsRelevant(string question) =>
            question.Contains("test", StringComparison.Ordinal) || question == "Wie geht es dir?";

        public Task<string> RunAsync(
            IReadOnlyDictionary<string, string> arguments,
            CancellationToken cancellationToken)
        {
            Calls.Add(string.Join(", ", arguments.Select(argument => $"{argument.Key}={argument.Value}")));
            return Error is null ? Task.FromResult("The value is 42.") : Task.FromException<string>(Error);
        }
    }

    private sealed class TrackingStream(byte[] content) : MemoryStream(content)
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
