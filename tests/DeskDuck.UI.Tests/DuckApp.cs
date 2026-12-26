using System.Diagnostics;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.LocalCommands;
using DeskDuck.TestSupport;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace DeskDuck.UI.Tests;

/// <summary>
/// Starts the real app with its own data folder and controls it without mouse and keyboard. An
/// installed DeskDuck and its settings are not used or changed.
/// </summary>
internal sealed class DuckApp : IAsyncDisposable
{
    /// <summary>The title of the main window. It is the same in every language.</summary>
    public const string CharacterWindow = "DeskDuck";

    /// <summary>The title of the window with the speech bubble.</summary>
    public const string BubbleWindow = "DeskDuck bubble";

    private const string EnableVariable = "DESKDUCK_UI_TESTS";
    private const string AppVariable = "DESKDUCK_UI_APP";

    private readonly UIA3Automation _automation = new();
    private readonly Process _process;
    private readonly LocalCommandClient _client;

    private DuckApp(AppPaths paths, Process process)
    {
        Paths = paths;
        _process = process;
        _client = new LocalCommandClient(paths);
    }

    public AppPaths Paths { get; }

    public bool HasExited => _process.HasExited;

    /// <summary>Starts the app, or skips the test when UI tests are not turned on.</summary>
    /// <param name="settings">
    /// The content of the settings file. Warnings and weather are off by default, so they cannot
    /// get in the way.
    /// </param>
    public static async Task<DuckApp> StartAsync(string? settings = null)
    {
        Assert.SkipUnless(
            string.Equals(Environment.GetEnvironmentVariable(EnableVariable), "true", StringComparison.OrdinalIgnoreCase),
            $"UI tests only run when {EnableVariable} is \"true\".");

        AppPaths paths = AppPaths.Create(
            AppContext.BaseDirectory, Directory.CreateTempSubdirectory("deskduck-ui-").FullName);
        await File.WriteAllTextAsync(paths.UserSettingsFile, settings ?? CreateSettings("de"));

        DuckApp app = new(paths, StartProcess(paths));
        try
        {
            // The app answers as soon as it is completely started.
            await Wait.UntilAsync(() => app.IsReady(), "the app is ready");
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    /// <summary>Creates settings with a language and without warnings, weather and RabbitMQ.</summary>
    public static string CreateSettings(string language) =>
        $$"""
        {
          "General": { "Language": "{{language}}" },
          "Publishers": { "SystemMonitor": { "Enabled": false }, "Weather": { "Enabled": false } },
          "DoNotDisturb": { "DuringFullScreen": false },
          "RabbitMQ": { "Enabled": false }
        }
        """;

    /// <summary>Starts the app again with the same data folder.</summary>
    public Process StartAgain() => StartProcess(Paths);

    public async Task SendAsync(LocalRequest request) =>
        Assert.Null((await _client.SendAsync(request)).Error);

    public Task NotifyAsync(string text, string source = "Test") =>
        SendAsync(new NotifyRequest(new NotificationMessage { Source = source, Title = source, Text = text }));

    /// <summary>Opens a window and waits until it is there.</summary>
    public async Task<AutomationElement> OpenAsync(WindowKind window, string title)
    {
        await SendAsync(new OpenWindowRequest(window));
        return await GetWindowAsync(title);
    }

    public Task<AutomationElement> GetWindowAsync(string title) =>
        Wait.ForAsync(() => FindWindow(title), $"the window '{title}' is open");

    public AutomationElement? FindWindow(string title) => _automation.GetDesktop().FindFirstChild(
        conditions => conditions.ByProcessId(_process.Id).And(conditions.ByName(title)));

    /// <summary>Waits until an element exists and returns it.</summary>
    public static Task<AutomationElement> GetAsync(AutomationElement window, string automationId) =>
        Wait.ForAsync(() => Find(window, automationId), $"the element '{automationId}' is visible");

    public static AutomationElement? Find(AutomationElement window, string automationId) =>
        window.FindFirstDescendant(automationId);

    /// <summary>Waits until an element has the expected text.</summary>
    public static Task WaitForTextAsync(AutomationElement window, string automationId, string expected) =>
        Wait.UntilAsync(
            () => Find(window, automationId)?.Name == expected, $"'{automationId}' shows '{expected}'");

    public static async Task ClickAsync(AutomationElement window, string automationId) =>
        (await GetAsync(window, automationId)).Patterns.Invoke.Pattern.Invoke();

    /// <summary>Returns everything that can be used and is visible at the moment.</summary>
    public static AutomationElement[] GetControls(AutomationElement window) =>
    [
        .. window.FindAllDescendants(conditions => conditions
            .ByControlType(ControlType.Button)
            .Or(conditions.ByControlType(ControlType.CheckBox))
            .Or(conditions.ByControlType(ControlType.ComboBox))
            .Or(conditions.ByControlType(ControlType.Edit))
            .Or(conditions.ByControlType(ControlType.ListItem))
            .Or(conditions.ByControlType(ControlType.RadioButton))
            .Or(conditions.ByControlType(ControlType.Slider))),
    ];

    /// <summary>Ends the app and checks that it ends without an error.</summary>
    public async Task CloseAsync()
    {
        await SendAsync(new ExitRequest());

        using CancellationTokenSource timeout = new(Wait.Timeout);
        await _process.WaitForExitAsync(timeout.Token);
        Assert.Equal(0, _process.ExitCode);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill();
            await _process.WaitForExitAsync();
        }

        _process.Dispose();
        _automation.Dispose();

        // After the end of a process, Windows can need a moment to close its files.
        await Wait.UntilAsync(TryDeleteData, "the data folder is deleted");
    }

    private static Process StartProcess(AppPaths paths)
    {
        ProcessStartInfo start = new(FindApp()) { UseShellExecute = false };
        start.Environment[AppPaths.DataDirectoryVariable] = paths.DataDirectory;
        return Process.Start(start)!;
    }

    private static string FindApp()
    {
        if (Environment.GetEnvironmentVariable(AppVariable) is { Length: > 0 } app)
            return app;

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DeskDuck.slnx")))
            root = root.Parent;

        Assert.NotNull(root);
        FileInfo? newest = root
            .GetDirectories(Path.Combine("src", "DeskDuck.Desktop", "bin"))[0]
            .GetFiles("DeskDuck.exe", SearchOption.AllDirectories)
            .Where(file => file.FullName.Contains($"{Path.DirectorySeparatorChar}x64{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .MaxBy(file => file.LastWriteTimeUtc);

        return newest?.FullName ?? throw new FileNotFoundException("Build DeskDuck.Desktop for x64 first.");
    }

    private bool TryDeleteData()
    {
        try
        {
            Directory.Delete(Paths.DataDirectory, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool IsReady()
    {
        Assert.False(_process.HasExited, "The app ended during its start.");
        return _client.SendAsync(new BringBackRequest()).GetAwaiter().GetResult().Error is null;
    }
}
