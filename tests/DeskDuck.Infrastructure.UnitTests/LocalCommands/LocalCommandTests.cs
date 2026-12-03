using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.LocalCommands;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace DeskDuck.Infrastructure.UnitTests.LocalCommands;

/// <summary>Uses real named pipes. Each test has its own name.</summary>
public sealed class LocalCommandTests : IAsyncDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly FakeNotificationCenter _notifications = new();
    private readonly FakeDoNotDisturb _doNotDisturb = new();
    private readonly Mock<IAppShell> _shell = new();
    private readonly ListLogger<LocalCommandServer> _logger = new();
    private readonly FakeTimeProvider _time = new();
    private readonly AppPaths _paths;
    private readonly LocalCommandServer _server;
    private readonly LocalCommandClient _client;

    public LocalCommandTests()
    {
        _paths = AppPaths.Create(_directory.FullPath, _directory.FullPath);
        _client = new LocalCommandClient(_paths);
        _server = new LocalCommandServer(
            _paths, new LocalRequestHandler(_notifications, _doNotDisturb, _shell.Object), _time, _logger);
    }

    public async ValueTask DisposeAsync()
    {
        await _server.StopAsync(CancellationToken.None);
        _server.Dispose();
        _directory.Dispose();
    }

    // Also checks that every kind of request survives the way through JSON.
    [Fact]
    public async Task EveryRequest_ReachesTheApp()
    {
        NotificationMessage message = new()
        {
            Source = "CI",
            Title = "Build – „fertig“",
            Text = "完成 ✔",
            Severity = NotificationSeverity.Success,
            Link = "https://example.com",
        };
        await _server.StartAsync(CancellationToken.None);

        LocalRequest[] requests =
        [
            new NotifyRequest(message),
            new OpenWindowRequest(WindowKind.Timers),
            new DoNotDisturbRequest(IsOn: true, Minutes: 30),
            new DoNotDisturbRequest(IsOn: false),
            new BringBackRequest(),
            new ExitRequest(),
        ];
        foreach (LocalRequest request in requests)
            Assert.Equal(new LocalResponse(), await _client.SendAsync(request));

        Assert.Equal([message], _notifications.Posted);
        Assert.Equal(["on 00:30:00", "off"], _doNotDisturb.Calls);
        _shell.Verify(shell => shell.Open(WindowKind.Timers), Times.Once);
        _shell.Verify(shell => shell.BringBackCharacter(), Times.Once);
        _shell.Verify(shell => shell.Shutdown(), Times.Once);
    }

    // The installer waits for this answer before it replaces the files.
    [Fact]
    public async Task RequestThatEndsTheApp_IsStillAnswered()
    {
        Task? stopping = null;
        _shell.Setup(shell => shell.Shutdown())
            .Callback(() => stopping = _server.StopAsync(CancellationToken.None));
        await _server.StartAsync(CancellationToken.None);

        Assert.Equal(new LocalResponse(), await _client.SendAsync(new ExitRequest()));

        await stopping!.WaitAsync(Wait.Timeout);
        Assert.True(_server.ExecuteTask?.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task RejectedRequest_ReturnsTheReason()
    {
        await _server.StartAsync(CancellationToken.None);

        LocalResponse response = await _client.SendAsync(new NotifyRequest(new NotificationMessage()));

        Assert.Contains("title or a text", response.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutARunningApp_TheAnswerSaysSo()
    {
        LocalResponse response = await _client.SendAsync(new BringBackRequest());

        Assert.Equal("DeskDuck is not running.", response.Error);
    }

    [Fact]
    public async Task AppThatDoesNotAnswer_OnlyBlocksForAShortTime()
    {
        await using NamedPipeServerStream silent = new(
            LocalProtocol.GetPipeName(_paths),
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        Task connected = silent.WaitForConnectionAsync();

        LocalResponse response = await _client.SendAsync(new BringBackRequest()).WaitAsync(Wait.Timeout);

        Assert.Equal("DeskDuck did not answer in time.", response.Error);
        Assert.True(connected.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task TooLongRequest_IsNotSent()
    {
        await _server.StartAsync(CancellationToken.None);
        NotificationMessage message = new() { Text = new string('x', LocalProtocol.MaxLength) };

        LocalResponse response = await _client.SendAsync(new NotifyRequest(message));

        Assert.Contains("longer than", response.Error, StringComparison.Ordinal);
        Assert.Empty(_notifications.Posted);
        Assert.Null((await _client.SendAsync(new BringBackRequest())).Error);
    }

    // Other programs could send anything. The app must not crash, hang or use a lot of memory.
    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"$type":"UnknownRequest"}""")]
    [InlineData("""{"$type":"OpenWindowRequest","Window":"Nowhere"}""")]
    [InlineData("""{"$type":"OpenWindowRequest","Window":99}""")]
    [InlineData("""{"$type":"NotifyRequest"}""")]
    [InlineData("""{"$type":"DoNotDisturbRequest","IsOn":true,"Minutes":-5}""")]
    public async Task InvalidRequest_IsAnsweredWithAnError(string json)
    {
        await _server.StartAsync(CancellationToken.None);

        string answer = await SendRawAsync(Encoding.UTF8.GetBytes(json));

        Assert.Contains("\"Error\":", answer, StringComparison.Ordinal);
        Assert.Empty(_notifications.Posted);
        Assert.Empty(_doNotDisturb.Calls);
        _shell.VerifyNoOtherCalls();
        Assert.Null((await _client.SendAsync(new BringBackRequest())).Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(LocalProtocol.MaxLength + 1)]
    [InlineData(int.MaxValue)]
    public async Task InvalidLength_IsRejectedBeforeAnythingIsRead(int length)
    {
        await _server.StartAsync(CancellationToken.None);

        Assert.Contains("not valid", await SendRawAsync([], length), StringComparison.Ordinal);

        Assert.Null((await _client.SendAsync(new BringBackRequest())).Error);
    }

    [Fact]
    public async Task ProgramThatEndsEarly_DoesNotBlockTheNextOne()
    {
        await _server.StartAsync(CancellationToken.None);
        await using (NamedPipeClientStream pipe = await ConnectAsync())
            await pipe.WriteAsync(new byte[] { 1, 2 });

        Assert.Null((await _client.SendAsync(new BringBackRequest())).Error);
    }

    // It connects and ends while an earlier request is still running. That must not turn off the
    // server until its next try. The clock stands still, so this try would never come here.
    [Fact]
    public async Task ProgramThatEndsWhileItWaits_DoesNotStopTheServer()
    {
        await _server.StartAsync(CancellationToken.None);
        await using (await ConnectAsync())
        {
            NamedPipeClientStream waiting = await ConnectAsync();
            await waiting.DisposeAsync();
        }

        Assert.Null((await _client.SendAsync(new BringBackRequest())).Error);
        Assert.Equal(0, _logger.Count(LogLevel.Warning));
    }

    [Fact]
    public async Task ProgramThatSendsNothing_OnlyBlocksForAShortTime()
    {
        await _server.StartAsync(CancellationToken.None);
        await using NamedPipeClientStream stuck = await ConnectAsync();

        await Wait.UntilAsync(
            () =>
            {
                _time.Advance(LocalProtocol.Timeout);
                return _logger.Entries.Any(entry => entry.Level == LogLevel.Debug);
            },
            "the connection was ended");

        Assert.Null((await _client.SendAsync(new BringBackRequest())).Error);
    }

    [Fact]
    public async Task SeveralPrograms_AreServedOneAfterTheOther()
    {
        await _server.StartAsync(CancellationToken.None);

        LocalResponse[] responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(number =>
            _client.SendAsync(new NotifyRequest(new NotificationMessage { Text = $"{number}" }))));

        Assert.All(responses, response => Assert.Null(response.Error));
        Assert.Equal(5, _notifications.Posted.Count);
    }

    // For example, if another program already uses this name. Everything else still works.
    [Fact]
    public async Task WhenTheNameIsTaken_TheServerTriesAgainLater()
    {
        NamedPipeServerStream other = new(
            LocalProtocol.GetPipeName(_paths), PipeDirection.InOut, 1, PipeTransmissionMode.Byte);
        try
        {
            await _server.StartAsync(CancellationToken.None);
            await Wait.UntilAsync(() => _logger.Count(LogLevel.Warning) == 1, "the problem was logged");
        }
        finally
        {
            await other.DisposeAsync();
        }

        await Wait.UntilAsync(
            () =>
            {
                _time.Advance(TimeSpan.FromMinutes(1));
                return _client.SendAsync(new BringBackRequest()).GetAwaiter().GetResult().Error is null;
            },
            "the server was reachable");
        Assert.False(_server.ExecuteTask?.IsCompleted);
    }

    // Pipe names are shared by all sessions of the computer. Previously all signed-in users had the
    // same name, and only the first one got a pipe.
    [Fact]
    public void PipeName_ContainsTheSession()
    {
        using Process process = Process.GetCurrentProcess();

        Assert.Equal($"{_paths.InstanceName}.{process.SessionId}.Commands", LocalProtocol.GetPipeName(_paths));
    }

    // Windows gives all instances of a name the access rules of the first one. Previously the app
    // joined a pipe that someone else had created first, possibly open to everyone.
    [Fact]
    public async Task PipeCreatedBySomeoneElse_IsNotJoined()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows shares the access rules of a pipe name.");
        await using NamedPipeServerStream other = new(
            LocalProtocol.GetPipeName(_paths), PipeDirection.InOut, 2, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        await _server.StartAsync(CancellationToken.None);

        await Wait.UntilAsync(() => _logger.Count(LogLevel.Warning) == 1, "the problem was logged");
    }

    // Programs that do not reveal their user could be another user's. They get no answer.
    [Fact]
    public async Task ProgramThatHidesItsUser_IsRefused()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "On Unix, .NET itself checks the other side.");
        await _server.StartAsync(CancellationToken.None);

        await using NamedPipeClientStream pipe = new(
            ".",
            LocalProtocol.GetPipeName(_paths),
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Anonymous);
        await pipe.ConnectAsync(Wait.Timeout, CancellationToken.None);
        byte[] request = Encoding.UTF8.GetBytes("""{"$type":"BringBackRequest"}""");
        byte[] prefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, request.Length);

        // The app closes the connection at once, so already writing can fail.
        int answered;
        try
        {
            await pipe.WriteAsync((byte[])[.. prefix, .. request]);
            using CancellationTokenSource timeout = new(Wait.Timeout);
            answered = await pipe.ReadAsync(prefix, timeout.Token);
        }
        catch (IOException)
        {
            answered = 0;
        }

        Assert.Equal(0, answered);
        await Wait.UntilAsync(() => _logger.Count(LogLevel.Warning) == 1, "the refusal was logged");
        _shell.Verify(shell => shell.BringBackCharacter(), Times.Never);

        // The app itself reveals its user and is still served.
        Assert.Null((await _client.SendAsync(new BringBackRequest())).Error);
    }

    [Fact]
    public async Task Stop_EndsWithoutAnError()
    {
        await _server.StartAsync(CancellationToken.None);

        await _server.StopAsync(CancellationToken.None);

        Assert.True(_server.ExecuteTask?.IsCompletedSuccessfully);
        Assert.Empty(_logger.Entries);
    }

    /// <summary>Sends exactly these bytes and returns the answer as text.</summary>
    private async Task<string> SendRawAsync(byte[] content, int? length = null)
    {
        byte[] prefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, length ?? content.Length);

        await using NamedPipeClientStream pipe = await ConnectAsync();
        await pipe.WriteAsync((byte[])[.. prefix, .. content]);

        using CancellationTokenSource timeout = new(Wait.Timeout);
        await pipe.ReadExactlyAsync(prefix, timeout.Token);
        byte[] answer = new byte[BinaryPrimitives.ReadInt32LittleEndian(prefix)];
        await pipe.ReadExactlyAsync(answer, timeout.Token);
        return Encoding.UTF8.GetString(answer);
    }

    // Like the real client, it reveals its user. .NET otherwise connects anonymously, and the app
    // refuses such programs.
    private async Task<NamedPipeClientStream> ConnectAsync()
    {
        NamedPipeClientStream pipe = new(
            ".",
            LocalProtocol.GetPipeName(_paths),
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(Wait.Timeout, CancellationToken.None);
        return pipe;
    }
}
