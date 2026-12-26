using System.CommandLine;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.LocalCommands;
using DeskDuck.TestSupport;
using Moq;

namespace DeskDuck.Cli.Tests;

/// <summary>Runs the real commands and receives them with the real server of the app.</summary>
public sealed class DeskDuckCommandTests : IAsyncDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("deskduck-cli-").FullName;
    private readonly FakeNotificationCenter _notifications = new();
    private readonly FakeDoNotDisturb _doNotDisturb = new();
    private readonly Mock<IAppShell> _shell = new();
    private readonly StringWriter _error = new();
    private readonly AppPaths _paths;
    private readonly LocalCommandServer _server;

    public DeskDuckCommandTests()
    {
        _paths = AppPaths.Create(AppContext.BaseDirectory, _folder);
        _server = new LocalCommandServer(
            _paths,
            new LocalRequestHandler(_notifications, _doNotDisturb, _shell.Object),
            TimeProvider.System,
            new ListLogger<LocalCommandServer>());
    }

    public async ValueTask DisposeAsync()
    {
        await _server.StopAsync(CancellationToken.None);
        _server.Dispose();
        await _error.DisposeAsync();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Notify_SendsTheTextWithDefaults()
    {
        await StartAppAsync();

        Assert.Equal(ExitCode.Success, await RunAsync("notify", "Build finished"));

        Assert.Equal(
            new NotificationMessage
            {
                Source = "CommandLine",
                Severity = NotificationSeverity.Info,
                Text = "Build finished",
            },
            Assert.Single(_notifications.Posted));
        Assert.Empty(_error.ToString());
    }

    [Fact]
    public async Task Notify_SendsAllOptions()
    {
        await StartAppAsync();

        Assert.Equal(ExitCode.Success, await RunAsync(
            "notify", "--title", "Build", "--source", "CI", "-s", "error", "-l", "https://example.com/1", "Failed"));

        Assert.Equal(
            new NotificationMessage
            {
                Source = "CI",
                Severity = NotificationSeverity.Error,
                Title = "Build",
                Text = "Failed",
                Link = "https://example.com/1",
            },
            Assert.Single(_notifications.Posted));
    }

    [Theory]
    [InlineData("chat", WindowKind.Chat)]
    [InlineData("Notifications", WindowKind.Notifications)]
    [InlineData("TIMERS", WindowKind.Timers)]
    [InlineData("settings", WindowKind.Settings)]
    public async Task Open_OpensTheWindow(string name, WindowKind window)
    {
        await StartAppAsync();

        Assert.Equal(ExitCode.Success, await RunAsync("open", name));

        _shell.Verify(shell => shell.Open(window), Times.Once);
    }

    [Fact]
    public async Task DoNotDisturb_IsTurnedOnAndOff()
    {
        await StartAppAsync();

        Assert.Equal(ExitCode.Success, await RunAsync("dnd", "on"));
        Assert.Equal(ExitCode.Success, await RunAsync("dnd", "on", "--minutes", "45"));
        Assert.Equal(ExitCode.Success, await RunAsync("dnd", "off"));

        Assert.Equal(["on", "on 00:45:00", "off"], _doNotDisturb.Calls);
    }

    [Fact]
    public async Task Show_BringsTheCharacterBack()
    {
        await StartAppAsync();

        Assert.Equal(ExitCode.Success, await RunAsync("show"));

        _shell.Verify(shell => shell.BringBackCharacter(), Times.Once);
    }

    [Fact]
    public async Task Exit_EndsTheApp()
    {
        await StartAppAsync();

        Assert.Equal(ExitCode.Success, await RunAsync("exit"));

        _shell.Verify(shell => shell.Shutdown(), Times.Once);
    }

    // Scripts have to be able to tell a wrong call from an app that is not running.
    [Fact]
    public async Task WithoutARunningApp_TheExitCodeSaysSo()
    {
        Assert.Equal(ExitCode.NotDelivered, await RunAsync("notify", "Hello"));

        Assert.Equal($"DeskDuck is not running.{Environment.NewLine}", _error.ToString());
    }

    public static TheoryData<string[]> WrongCalls() => new((string[][])
    [
        ["notify"],
        ["notify", " "],
        ["notify", "Hello", "--severity", "loud"],
        ["notify", "Hello", "--severity", "99"],
        ["notify", "Hello", "--link", "file:///C:/Windows/System32/calc.exe"],
        ["notify", "Hello", "--link", "example.com"],
        ["open"],
        ["open", "nowhere"],
        ["open", "99"],
        ["dnd", "on", "--minutes", "0"],
        ["dnd", "on", "--minutes", "1441"],
        ["dnd", "on", "--minutes", "soon"],
        ["unknown"],
    ]);

    [Theory]
    [MemberData(nameof(WrongCalls))]
    public async Task WrongCall_IsExplainedAndNotSent(string[] arguments)
    {
        await StartAppAsync();

        Assert.Equal(1, await RunAsync(arguments));

        Assert.NotEmpty(_error.ToString());
        Assert.Empty(_notifications.Posted);
        Assert.Empty(_doNotDisturb.Calls);
        _shell.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RabbitMq_WithoutABroker_ShowsTheReasonInOneLine()
    {
        WriteSettings("""{"RabbitMQ":{"HostName":"localhost","Port":1}}""");

        Assert.Equal(ExitCode.NotDelivered, await RunAsync("notify", "Hello", "--rabbitmq"));

        string line = Assert.Single(GetErrors());
        Assert.StartsWith(
            "The notification from CommandLine could not be published: ", line, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RabbitMq_WithoutEncryption_IsNotUsedForOtherComputers()
    {
        WriteSettings("""{"RabbitMQ":{"HostName":"rabbit.example.com","Password":"secret"}}""");

        Assert.Equal(ExitCode.NotDelivered, await RunAsync("notify", "Hello", "--rabbitmq"));

        string line = Assert.Single(GetErrors());
        Assert.Contains("would not be encrypted", line, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RabbitMq_WithInvalidSettings_ExplainsThem()
    {
        WriteSettings("""{"RabbitMQ":{"Port":70000}}""");

        Assert.Equal(ExitCode.NotDelivered, await RunAsync("notify", "Hello", "--rabbitmq"));

        Assert.Contains("Port", Assert.Single(GetErrors()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RabbitMq_WithAnUnreadableFile_ExplainsTheProblem()
    {
        WriteSettings("{ broken");

        Assert.Equal(ExitCode.NotDelivered, await RunAsync("notify", "Hello", "--rabbitmq"));

        Assert.Contains(_paths.UserSettingsFile, Assert.Single(GetErrors()), StringComparison.Ordinal);
    }

    private Task StartAppAsync() => _server.StartAsync(CancellationToken.None);

    private Task<int> RunAsync(params string[] arguments) => DeskDuckCommand.Create(_paths)
        .Parse(arguments)
        .InvokeAsync(new InvocationConfiguration { Output = TextWriter.Null, Error = _error });

    private void WriteSettings(string json) => File.WriteAllText(_paths.UserSettingsFile, json);

    private string[] GetErrors() =>
        _error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
}
