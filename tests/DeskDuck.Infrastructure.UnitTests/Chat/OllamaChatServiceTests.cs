using System.Net;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Infrastructure.Chat;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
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
        new(new OllamaOptions { Url = "http://ollama.local:1234", Model = "default-model", Prompt = "Du bist eine Ente." });

    private readonly LiveOptions<OllamaOptions> _options;

    public OllamaChatServiceTests() => _options = _monitor.ToLiveOptions();

    public void Dispose() => _options.Dispose();

    [Fact]
    public async Task Reply_IsStreamedInParts()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(TwoPartReply);

        Assert.Equal(["Quack ", "quack!"], await ReadReplyAsync(handler));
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

    [Fact]
    public async Task Request_WithoutPrompt_HasNoSystemMessage()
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

    [Fact]
    public async Task Reply_WithoutText_IsAnError()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(
            """{"model":"m","created_at":"2026-01-01T00:00:00Z","done":true}""");

        ChatServiceException error =
            await Assert.ThrowsAsync<ChatServiceException>(() => ReadReplyAsync(handler));

        Assert.Contains("keine Antwort", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reply_WhenOllamaIsNotRunning_IsAnUnderstandableError()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.Throwing(new HttpRequestException("connection refused"));

        ChatServiceException error =
            await Assert.ThrowsAsync<ChatServiceException>(() => ReadReplyAsync(handler));

        Assert.Contains("Läuft Ollama", error.Message, StringComparison.Ordinal);
        Assert.IsType<HttpRequestException>(error.InnerException);
    }

    [Fact]
    public async Task Reply_WhenTheModelIsMissing_IsAnUnderstandableError()
    {
        using StubHttpMessageHandler handler = StubHttpMessageHandler.ReturningJson(
            """{"error":"model not found"}""", HttpStatusCode.NotFound);

        await Assert.ThrowsAsync<ChatServiceException>(() => ReadReplyAsync(handler));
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

        await using (IAsyncEnumerator<string> reply =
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

        Assert.Equal(["llama3.2:latest", "mistral:latest"], await Create(handler).GetAvailableModelsAsync());
    }

    [Fact]
    public async Task Models_WhenOllamaIsNotRunning_AreAnError()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.Throwing(new HttpRequestException("connection refused"));

        await Assert.ThrowsAsync<ChatServiceException>(() => Create(handler).GetAvailableModelsAsync());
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

        Task<IReadOnlyList<string>> loading = Create(handler).GetAvailableModelsAsync();
        await started.Task.WaitAsync(Wait.Timeout);
        _time.Advance(OllamaChatService.ModelListTimeout);

        await Assert.ThrowsAsync<ChatServiceException>(() => loading.WaitAsync(Wait.Timeout));
    }

    private static async Task<List<string>> ReadReplyAsync(
        OllamaChatService service,
        string? model = null,
        CancellationToken cancellationToken = default)
    {
        List<string> parts = [];
        await foreach (string part in service.StreamReplyAsync(History, model, cancellationToken))
            parts.Add(part);

        return parts;
    }

    private Task<List<string>> ReadReplyAsync(HttpMessageHandler handler, string? model = null) =>
        ReadReplyAsync(Create(handler), model);

    private OllamaChatService Create(HttpMessageHandler handler) =>
        new(_options, new StubHttpClientFactory(handler), _time, new ListLogger<OllamaChatService>());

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
