using System.Diagnostics;
using System.Globalization;
using System.Resources;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Localization;
using DeskDuck.TestSupport;
using FlaUI.Core.AutomationElements;

// Several apps at once would cover each other and make the computer slow.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace DeskDuck.UI.Tests;

public sealed class AppTests
{
    private static readonly (WindowKind Window, string TitleKey)[] Windows =
    [
        (WindowKind.Chat, "ChatTitle"),
        (WindowKind.Notifications, "Notifications"),
        (WindowKind.Timers, "Timers"),
        (WindowKind.Settings, "Settings"),
    ];

    private static readonly string[] SettingsPages =
        ["NavGeneral", "NavCharacter", "NavNotifications", "NavPublishers", "NavBroker", "NavHotkeys"];

    public static TheoryData<string> Languages() => [.. AppLanguage.Available];

    // This also finds errors in the XAML files, for example a text that does not exist.
    [Theory]
    [MemberData(nameof(Languages))]
    public async Task EveryWindow_OpensInEveryLanguageWithNamesForScreenReaders(string language)
    {
        await using DuckApp app = await DuckApp.StartAsync(DuckApp.CreateSettings(language));
        ResourceManager texts = new("DeskDuck.Core.Localization.Strings", typeof(Strings).Assembly);

        foreach ((WindowKind kind, string titleKey) in Windows)
        {
            string title = texts.GetString(titleKey, CultureInfo.GetCultureInfo(language))!;
            AutomationElement window = await app.OpenAsync(kind, title);
            AssertControlsAreAccessible(window);

            if (kind != WindowKind.Settings)
                continue;

            foreach (string page in SettingsPages)
            {
                (await DuckApp.GetAsync(window, page)).Patterns.SelectionItem.Pattern.Select();
                await Task.Delay(300);
                AssertControlsAreAccessible(window);
            }
        }

        Assert.False(app.HasExited);
        await app.CloseAsync();
    }

    [Fact]
    public async Task SecondStart_EndsAtOnceAndTheFirstAppContinues()
    {
        await using DuckApp app = await DuckApp.StartAsync();

        using Process second = app.StartAgain();
        using CancellationTokenSource timeout = new(Wait.Timeout);
        await second.WaitForExitAsync(timeout.Token);

        Assert.Equal(0, second.ExitCode);
        Assert.False(app.HasExited);
        await app.CloseAsync();
    }

    [Fact]
    public async Task OldSettings_AreUpgradedAndTheSecretsEncrypted()
    {
        await using DuckApp app = await DuckApp.StartAsync(
            """
            {
              "General": { "Language": "de" },
              "Duck": { "Speed": 1.5, "MaxWaitSeconds": 30 },
              "RabbitMQ": { "Enabled": false, "Password": "old-secret" }
            }
            """);

        string settings = await File.ReadAllTextAsync(app.Paths.UserSettingsFile);

        Assert.DoesNotContain("old-secret", settings, StringComparison.Ordinal);
        Assert.Contains("dpapi:", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Duck\"", settings, StringComparison.Ordinal);
        await app.CloseAsync();
    }

    [Fact]
    public async Task SettingsFromAnotherComputer_DoNotPreventTheStart()
    {
        await using DuckApp app = await DuckApp.StartAsync(
            DuckApp.CreateSettings("de").Replace(
                "\"RabbitMQ\": {", "\"RabbitMQ\": { \"Password\": \"dpapi:AAAA\",", StringComparison.Ordinal));

        AutomationElement bubble = await app.GetWindowAsync(DuckApp.BubbleWindow);
        AutomationElement text = await DuckApp.GetAsync(bubble, "BubbleText");

        Assert.Contains("lässt sich nicht mehr lesen", text.Name, StringComparison.Ordinal);
        await app.CloseAsync();
    }

    private static void AssertControlsAreAccessible(AutomationElement window)
    {
        AutomationElement[] controls = DuckApp.GetControls(window);
        Assert.NotEmpty(controls);

        foreach (AutomationElement control in controls.Where(control => control.IsAvailable))
        {
            // The parts of a control, for example the arrows of a number box, belong to that control.
            if (!control.Properties.IsKeyboardFocusable.ValueOrDefault)
                continue;

            Assert.False(
                string.IsNullOrWhiteSpace(control.Properties.Name.ValueOrDefault),
                $"{control.ControlType} '{control.Properties.AutomationId.ValueOrDefault}' in '{window.Name}' has no name.");
        }
    }
}
