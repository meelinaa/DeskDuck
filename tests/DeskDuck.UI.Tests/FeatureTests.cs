using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Core.Features.Shell;
using DeskDuck.TestSupport;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace DeskDuck.UI.Tests;

/// <summary>Uses the most important functions in the real app.</summary>
public sealed partial class FeatureTests
{
    // Previously this needed RabbitMQ. Here it is turned off completely.
    [Fact]
    public async Task Notifications_WorkWithoutRabbitMq()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement bubble = await app.GetWindowAsync(DuckApp.BubbleWindow);
        Assert.Null(DuckApp.Find(bubble, "BubbleText"));

        await app.NotifyAsync("Eins", "Kalender");
        await app.NotifyAsync("Zwei");
        await app.NotifyAsync("Drei");

        await DuckApp.WaitForTextAsync(bubble, "BubbleText", "Eins");
        Assert.Equal("Kalender", DuckApp.Find(bubble, "BubbleTitle")?.Name);
        await DuckApp.WaitForTextAsync(bubble, "CloseAll", "Alle schließen (3)");

        await DuckApp.ClickAsync(bubble, "CloseNotification");
        await DuckApp.WaitForTextAsync(bubble, "BubbleText", "Zwei");

        await DuckApp.ClickAsync(bubble, "CloseAll");
        await Wait.UntilAsync(() => DuckApp.Find(bubble, "BubbleText") is null, "the bubble is closed");
        await app.CloseAsync();
    }

    [Fact]
    public async Task DoNotDisturb_HoldsBackNotificationsUntilItIsTurnedOff()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement bubble = await app.GetWindowAsync(DuckApp.BubbleWindow);
        AutomationElement window = await app.OpenAsync(WindowKind.Notifications, "Meldungen");

        // With the timer button.
        await DuckApp.ClickAsync(window, "DoNotDisturb30");
        await Wait.UntilAsync(
            () => DuckApp.Find(window, "DoNotDisturbStatus")?.Name.StartsWith("Eingeschaltet bis", StringComparison.Ordinal) == true,
            "the end of the timer is shown");
        await app.NotifyAsync("Später");

        // The notification is in the history, but not in the bubble.
        AutomationElement history = await DuckApp.GetAsync(window, "History");
        await Wait.UntilAsync(
            () => history.FindFirstDescendant(conditions => conditions.ByName("Später")) is not null,
            "the notification is in the history");
        Assert.Null(DuckApp.Find(bubble, "BubbleText"));

        // With the switch.
        (await DuckApp.GetAsync(window, "DoNotDisturb")).Patterns.Toggle.Pattern.Toggle();
        await Wait.UntilAsync(
            () => DuckApp.Find(bubble, "BubbleText")?.Name.Contains("verpasst: 1", StringComparison.Ordinal) == true,
            "the summary is shown");
        await app.CloseAsync();
    }

    [Fact]
    public async Task FocusTimer_CountsDownAndTurnsOnDoNotDisturb()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement window = await app.OpenAsync(WindowKind.Timers, "Fokus und Erinnerungen");
        Assert.Equal("25:00", (await DuckApp.GetAsync(window, "FocusTime")).Name);

        await DuckApp.ClickAsync(window, "StartFocus");
        await Wait.UntilAsync(
            () => DuckApp.Find(window, "FocusTime")?.Name.StartsWith("24:", StringComparison.Ordinal) == true,
            "the time is running");
        Assert.Equal("Fokus", DuckApp.Find(window, "FocusPhase")?.Name);

        AutomationElement notifications = await app.OpenAsync(WindowKind.Notifications, "Meldungen");
        await DuckApp.WaitForTextAsync(
            notifications, "DoNotDisturbStatus", "Eingeschaltet, solange die Fokuszeit läuft.");

        await DuckApp.ClickAsync(window, "ResetFocus");
        await DuckApp.WaitForTextAsync(window, "FocusTime", "25:00");
        await DuckApp.WaitForTextAsync(notifications, "DoNotDisturbStatus", "Meldungen werden angezeigt.");
        await app.CloseAsync();
    }

    [Fact]
    public async Task FocusTimer_ShowsTheTimeAboveTheCharacterAndAnnouncesEachPhase()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement character = await app.GetWindowAsync(DuckApp.CharacterWindow);
        AutomationElement bubble = await app.GetWindowAsync(DuckApp.BubbleWindow);
        AutomationElement window = await app.OpenAsync(WindowKind.Timers, "Fokus und Erinnerungen");
        Assert.Null(DuckApp.Find(character, "FocusCountdown"));

        // Announced although "do not disturb" is on while focusing.
        await DuckApp.ClickAsync(window, "StartFocus");
        await DuckApp.WaitForTextAsync(
            bubble, "BubbleText", "Fokuszeit: 25 Min. Bis zur Pause landen andere Meldungen im Verlauf.");
        await Wait.UntilAsync(
            () => DuckApp.Find(character, "FocusCountdown")?.Name.StartsWith("Fokus: noch 2", StringComparison.Ordinal) == true,
            "the time is shown above the character");

        await DuckApp.ClickAsync(bubble, "CloseNotification");
        await DuckApp.ClickAsync(window, "SkipFocus");
        await DuckApp.WaitForTextAsync(bubble, "BubbleText", "Kurze Pause: 5 Min. Zeit zum Durchatmen.");
        await Wait.UntilAsync(
            () => DuckApp.Find(character, "FocusCountdown")?.Name.StartsWith("Kurze Pause: noch", StringComparison.Ordinal) == true,
            "the break is shown above the character");

        // It can be turned off while the timer runs, and the choice is kept.
        (await DuckApp.GetAsync(window, "ShowCountdown")).Patterns.Toggle.Pattern.Toggle();
        await Wait.UntilAsync(() => DuckApp.Find(character, "FocusCountdown") is null, "the time is hidden");
        JsonNode? stored = JsonNode.Parse(await File.ReadAllTextAsync(app.Paths.UserSettingsFile));
        Assert.False((bool?)stored?["Focus"]?["ShowCountdown"]);
        await app.CloseAsync();
    }

    [Fact]
    public async Task Reminder_CanBeAddedAndIsStored()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement window = await app.OpenAsync(WindowKind.Timers, "Fokus und Erinnerungen");
        AutomationElement add = await DuckApp.GetAsync(window, "AddReminder");
        Assert.False(add.IsEnabled);

        (await DuckApp.GetAsync(window, "ReminderText")).Patterns.Value.Pattern.SetValue("Wasser trinken");
        await Wait.UntilAsync(() => add.IsEnabled, "the reminder can be added");
        add.Patterns.Invoke.Pattern.Invoke();

        await Wait.UntilAsync(
            () => window.FindFirstDescendant(conditions => conditions.ByName("Wasser trinken")) is not null,
            "the reminder is in the list");
        await app.CloseAsync();
        JsonNode stored = JsonNode.Parse(
            await File.ReadAllTextAsync(Path.Combine(app.Paths.DataDirectory, "reminders.json")))!;
        Assert.Equal("Wasser trinken", (string?)stored["Reminders"]![0]!["Text"]);
    }

    // Choosing another animal also has to reach the character that is already walking around.
    [Fact]
    public async Task Settings_ChangeTheCharacterAndEncryptTheApiKey()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement main = await app.GetWindowAsync(DuckApp.CharacterWindow);
        await DuckApp.WaitForTextAsync(main, "Character", "Ente");
        AutomationElement window = await app.OpenAsync(WindowKind.Settings, "Einstellungen");

        (await DuckApp.GetAsync(window, "NavCharacter")).Patterns.SelectionItem.Pattern.Select();
        AutomationElement characters = await DuckApp.GetAsync(window, "Characters");
        AutomationElement[] items = await Wait.ForAsync(
            () => characters.FindAllChildren(c => c.ByControlType(ControlType.ListItem)) is { Length: 7 } all
                ? all
                : null,
            "all characters are shown");
        items[2].Patterns.SelectionItem.Pattern.Select();

        (await DuckApp.GetAsync(window, "NavPublishers")).Patterns.SelectionItem.Pattern.Select();
        (await DuckApp.GetAsync(window, "WeatherEnabled")).Patterns.Toggle.Pattern.Toggle();
        (await DuckApp.GetAsync(window, "ApiKey")).Patterns.Value.Pattern.SetValue("my-secret-key");
        await DuckApp.ClickAsync(window, "Save");

        await Wait.UntilAsync(() => app.FindWindow("Einstellungen") is null, "the settings are closed");
        await DuckApp.WaitForTextAsync(main, "Character", "Katze");
        string settings = await File.ReadAllTextAsync(app.Paths.UserSettingsFile);
        Assert.DoesNotContain("my-secret-key", settings, StringComparison.Ordinal);
        Assert.Contains("\"ApiKey\": \"dpapi:", settings, StringComparison.Ordinal);
        await app.CloseAsync();
    }

    [Fact]
    public async Task Settings_WithAMistake_StayOpenAndExplainIt()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement window = await app.OpenAsync(WindowKind.Settings, "Einstellungen");

        (await DuckApp.GetAsync(window, "NavBroker")).Patterns.SelectionItem.Pattern.Select();
        (await DuckApp.GetAsync(window, "BrokerEnabled")).Patterns.Toggle.Pattern.Toggle();
        (await DuckApp.GetAsync(window, "HostName")).Patterns.Value.Pattern.SetValue(" ");
        await DuckApp.ClickAsync(window, "Save");

        await Wait.UntilAsync(
            () => window.FindFirstDescendant(
                conditions => conditions.ByName("Server", PropertyConditionFlags.MatchSubstring)
                    .And(conditions.ByControlType(ControlType.Text))
                    .And(conditions.ByName("RabbitMQ", PropertyConditionFlags.MatchSubstring))) is not null,
            "the mistake is explained");
        Assert.NotNull(app.FindWindow("Einstellungen"));
        Assert.Contains(
            "\"Enabled\": false", await File.ReadAllTextAsync(app.Paths.UserSettingsFile), StringComparison.Ordinal);
        await app.CloseAsync();
    }

    // Without encryption, the password could be read on the network.
    [Fact]
    public async Task Settings_WarnAboutAnUnencryptedConnection()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement window = await app.OpenAsync(WindowKind.Settings, "Einstellungen");
        (await DuckApp.GetAsync(window, "NavBroker")).Patterns.SelectionItem.Pattern.Select();
        (await DuckApp.GetAsync(window, "BrokerEnabled")).Patterns.Toggle.Pattern.Toggle();
        AutomationElement hostName = await DuckApp.GetAsync(window, "HostName");
        Assert.False(IsWarningVisible(window));

        hostName.Patterns.Value.Pattern.SetValue("rabbit.example.com");
        await Wait.UntilAsync(() => IsWarningVisible(window), "the warning is visible");

        (await DuckApp.GetAsync(window, "UseTls")).Patterns.Toggle.Pattern.Toggle();
        await Wait.UntilAsync(() => !IsWarningVisible(window), "the warning is gone");
        await app.CloseAsync();
    }

    [Fact]
    public async Task Chat_WithoutOllama_OffersToConnectAgain()
    {
        // Nothing can ever listen on port 1, so this does not depend on an installed Ollama.
        await using DuckApp app = await DuckApp.StartAsync(DuckApp.CreateSettings("de").Replace(
            "\"General\":", "\"Ollama\": { \"Url\": \"http://127.0.0.1:1\" }, \"General\":", StringComparison.Ordinal));
        AutomationElement window = await app.OpenAsync(WindowKind.Chat, "Chat mit DeskDuck");
        await DuckApp.WaitForTextAsync(window, "ChatStatus", "Offline – läuft Ollama?");
        await DuckApp.GetAsync(window, "Reconnect");

        (await DuckApp.GetAsync(window, "ChatInput")).Patterns.Value.Pattern.SetValue("Hallo");
        AutomationElement send = await DuckApp.GetAsync(window, "ChatSend");
        await Wait.UntilAsync(() => send.IsEnabled, "the message can be sent");
        send.Patterns.Invoke.Pattern.Invoke();

        AutomationElement messages = await DuckApp.GetAsync(window, "ChatMessages");
        await Wait.UntilAsync(
            () => messages.FindFirstDescendant(
                c => c.ByName("Läuft Ollama?", PropertyConditionFlags.MatchSubstring)) is not null,
            "the problem is explained");
        await app.CloseAsync();
    }

    [Fact]
    public async Task OpeningAWindowTwice_ShowsTheSameWindow()
    {
        await using DuckApp app = await DuckApp.StartAsync();
        AutomationElement first = await app.OpenAsync(WindowKind.Timers, "Fokus und Erinnerungen");
        int handle = first.Properties.NativeWindowHandle.Value.ToInt32();

        await app.SendAsync(new OpenWindowRequest(WindowKind.Timers));
        await Task.Delay(500);

        Assert.Equal(
            handle, (await app.GetWindowAsync("Fokus und Erinnerungen")).Properties.NativeWindowHandle.Value.ToInt32());
        first.Patterns.Window.Pattern.Close();
        await Wait.UntilAsync(() => app.FindWindow("Fokus und Erinnerungen") is null, "the window is closed");
        Assert.False(app.HasExited);
        await app.CloseAsync();
    }

    // Previously Windows chose the place, usually the top left corner.
    [Fact]
    public async Task Windows_OpenInTheMiddleOfTheScreen()
    {
        await using DuckApp app = await DuckApp.StartAsync();

        foreach ((WindowKind kind, string title) in new[]
        {
            (WindowKind.Chat, "Chat mit DeskDuck"),
            (WindowKind.Notifications, "Meldungen"),
            (WindowKind.Timers, "Fokus und Erinnerungen"),
            (WindowKind.Settings, "Einstellungen"),
        })
        {
            AutomationElement window = await app.OpenAsync(kind, title);
            System.Drawing.Rectangle bounds = window.BoundingRectangle;
            int[] work = GetWorkArea(window.Properties.NativeWindowHandle.Value);

            // At most one pixel off, because an odd difference is rounded.
            Assert.InRange((bounds.Left + bounds.Right) - (work[0] + work[2]), -2, 2);
            Assert.InRange((bounds.Top + bounds.Bottom) - (work[1] + work[3]), -2, 2);
        }

        await app.CloseAsync();
    }

    private static bool IsWarningVisible(AutomationElement window) =>
        DuckApp.Find(window, "UnencryptedWarning") is { } warning && !warning.IsOffscreen;

    /// <summary>Returns the left, top, right and bottom edge of the usable part of the window's monitor.</summary>
    private static int[] GetWorkArea(nint window)
    {
        // MONITORINFO: its size, the whole monitor, the usable part and the flags.
        int[] info = new int[10];
        info[0] = info.Length * sizeof(int);
        Assert.True(GetMonitorInfo(MonitorFromWindow(window, NearestMonitor), info));
        return info[5..9];
    }

    private const uint NearestMonitor = 2;

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, [In, Out] int[] info);
}
