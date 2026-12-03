using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;
using DeskDuck.Core.Localization;
using DeskDuck.Core.UnitTests.Characters;
using DeskDuck.TestSupport;

namespace DeskDuck.Core.UnitTests.Settings;

public sealed class SettingsViewModelTests
{
    /// <summary>Settings in which every single value differs from the default.</summary>
    private static readonly UserSettings Unusual = new()
    {
        General = new GeneralOptions { Language = "fr", Character = "cat", ShowCoordinates = false },
        Duck = new DuckOptions { Speed = 3.5, MinWaitSeconds = 2, MaxWaitSeconds = 8 },
        Publishers = new PublisherSettings
        {
            SystemMonitor = new SystemMonitorOptions
            {
                Enabled = false,
                CheckIntervalSeconds = 42,
                BatteryWarningEnabled = false,
                BatteryWarningThresholdPercent = 11,
                CpuWarningEnabled = false,
                CpuWarningThresholdPercent = 71,
                CpuWarningAfterSeconds = 99,
                RamWarningEnabled = false,
                RamWarningThresholdPercent = 81,
            },
            Weather = new WeatherOptions
            {
                Enabled = false,
                IntervalMinutes = 45,
                ApiKey = "key",
                DefaultCity = "Bremen",
                OverrideCity = "Hamburg",
            },
        },
        Notifications = new NotificationOptions
        {
            DisplaySeconds = 12,
            Rules =
            [
                new SenderRule { Source = "CI", Mode = SenderMode.Important, DisplaySeconds = 60 },
                new SenderRule { Source = "Spam", Mode = SenderMode.Muted },
            ],
        },
        DoNotDisturb = new DoNotDisturbOptions
        {
            DuringFullScreen = false,
            ScheduleEnabled = true,
            ScheduleStart = new TimeOnly(20, 15),
            ScheduleEnd = new TimeOnly(6, 45),
        },
        Focus = new FocusOptions { FocusMinutes = 50, DoNotDisturb = false },
        Hotkeys = new HotkeyOptions
        {
            BringBackEnabled = false,
            BringBack = "Ctrl+Alt+F1",
            MenuEnabled = false,
            Menu = "Shift+Win+M",
        },
        Chat = new ChatOptions { SaveConversations = false, UseTools = false },
        Broker = new BrokerOptions
        {
            Enabled = false,
            HostName = "rabbit.example.com",
            Port = 5999,
            UserName = "user",
            Password = " pass word ",
            QueueName = "queue",
            UseTls = true,
            TlsServerName = "other.example.com",
            CaCertificateFile = "ca.pem",
            AllowUnencryptedNetwork = true,
        },
    };

    private readonly FakeSettingsRepository _repository = new() { Stored = Unusual };
    private readonly FakeCharacterCatalog _catalog = new("duck", "cat");
    private readonly FakeAutostart _autostart = new();

    // Covers every field at once: what is not shown or not changed must stay as it is.
    // Previously this reset the default city to "Berlin".
    [Fact]
    public async Task Save_WithoutEdits_ChangesNothing()
    {
        Assert.True(await Create().SaveAsync());

        Assert.Equal(1, _repository.SaveCount);
        Assert.Equal(Unusual, _repository.Stored);
    }

    [Fact]
    public async Task Save_WithTheDefaults_ChangesNothing()
    {
        _repository.Stored = new UserSettings();

        Assert.True(await Create().SaveAsync());

        Assert.Equal(new UserSettings(), _repository.Stored);
    }

    [Fact]
    public async Task Save_StoresTheEditedValues()
    {
        SettingsViewModel viewModel = Create();
        viewModel.General.ShowCoordinates = true;
        viewModel.Character.Speed = 7.5;
        viewModel.Publishers.CpuSeconds = 15;
        viewModel.Publishers.WeatherApiKey = "  new key  ";
        viewModel.Publishers.WeatherCity = " Köln ";
        viewModel.Notifications.ScheduleStart = new TimeSpan(23, 30, 0);
        viewModel.Broker.HostName = " localhost ";
        viewModel.Broker.Password = " secret ";
        viewModel.Hotkeys.Menu = "shift+alt+q";

        Assert.True(await viewModel.SaveAsync());

        UserSettings stored = _repository.Stored;
        Assert.True(stored.General.ShowCoordinates);
        Assert.Equal(7.5, stored.Duck.Speed);
        Assert.Equal(15, stored.Publishers.SystemMonitor.CpuWarningAfterSeconds);
        Assert.Equal("new key", stored.Publishers.Weather.ApiKey);
        Assert.Equal("Köln", stored.Publishers.Weather.OverrideCity);
        Assert.Equal(new TimeOnly(23, 30), stored.DoNotDisturb.ScheduleStart);
        Assert.Equal("localhost", stored.Broker.HostName);
        Assert.Equal("Alt+Shift+Q", stored.Hotkeys.Menu);

        // Spaces can be part of a password.
        Assert.Equal(" secret ", stored.Broker.Password);
    }

    // An emptied number box reports NaN. Previously that was stored as 0, so the weather was
    // requested every minute.
    [Fact]
    public async Task Save_WithEmptyNumberBoxes_KeepsTheStoredValues()
    {
        SettingsViewModel viewModel = Create();
        viewModel.Character.Speed = double.NaN;
        viewModel.Character.MinWait = double.NaN;
        viewModel.Character.MaxWait = double.NaN;
        viewModel.Notifications.DisplaySeconds = double.NaN;
        viewModel.Publishers.CheckInterval = double.NaN;
        viewModel.Publishers.CpuSeconds = double.NaN;
        viewModel.Publishers.WeatherInterval = double.NaN;
        viewModel.Broker.Port = double.NaN;

        Assert.True(await viewModel.SaveAsync());

        Assert.Equal(Unusual, _repository.Stored);
    }

    [Theory]
    [InlineData(-5, 1, 1, 0.1, 3, 1, 0)]
    [InlineData(1e12, 3600, 1440, 50, 600, 65535, 3600)]
    public async Task Save_LimitsValuesToTheAllowedRange(
        double input,
        int expectedSeconds,
        int expectedMinutes,
        double expectedSpeed,
        int expectedDisplaySeconds,
        int expectedPort,
        int expectedCpuSeconds)
    {
        SettingsViewModel viewModel = Create();
        viewModel.Publishers.CheckInterval = input;
        viewModel.Publishers.WeatherInterval = input;
        viewModel.Publishers.CpuSeconds = input;
        viewModel.Character.Speed = input;
        viewModel.Notifications.DisplaySeconds = input;
        viewModel.Notifications.Rules[0].DisplaySeconds = input;
        viewModel.Broker.Port = input;

        Assert.True(await viewModel.SaveAsync());

        UserSettings stored = _repository.Stored;
        Assert.Equal(expectedSeconds, stored.Publishers.SystemMonitor.CheckIntervalSeconds);
        Assert.Equal(expectedMinutes, stored.Publishers.Weather.IntervalMinutes);
        Assert.Equal(expectedCpuSeconds, stored.Publishers.SystemMonitor.CpuWarningAfterSeconds);
        Assert.Equal(expectedSpeed, stored.Duck.Speed);
        Assert.Equal(expectedDisplaySeconds, stored.Notifications.DisplaySeconds);
        Assert.Equal(expectedDisplaySeconds, stored.Notifications.Rules[0].DisplaySeconds);
        Assert.Equal(expectedPort, stored.Broker.Port);
    }

    public static TheoryData<string, Action<SettingsViewModel>, Action<SettingsViewModel>> Mistakes() => new()
    {
        {
            "Wartezeit",
            viewModel => viewModel.Character.MinWait = 20,
            viewModel => viewModel.Character.MaxWait = 30
        },
        {
            "Server",
            viewModel => viewModel.Broker.HostName = " ",
            viewModel => viewModel.Broker.HostName = "localhost"
        },
        {
            "Warteschlange",
            viewModel => viewModel.Broker.QueueName = "",
            viewModel => viewModel.Broker.QueueName = "queue"
        },
        {
            "Ruhezeit",
            viewModel => viewModel.Notifications.ScheduleEnd = viewModel.Notifications.ScheduleStart,
            viewModel => viewModel.Notifications.ScheduleEnabled = false
        },
        {
            "Tastenkürzel",
            viewModel => (viewModel.Hotkeys.MenuEnabled, viewModel.Hotkeys.Menu) = (true, "M"),
            viewModel => viewModel.Hotkeys.MenuEnabled = false
        },
        {
            "Tastenkürzel",
            viewModel =>
            {
                viewModel.Hotkeys.MenuEnabled = viewModel.Hotkeys.BringBackEnabled = true;
                viewModel.Hotkeys.Menu = viewModel.Hotkeys.BringBack.ToLowerInvariant();
            },
            viewModel => viewModel.Hotkeys.Menu = "Ctrl+Alt+F2"
        },
    };

    [Theory]
    [MemberData(nameof(Mistakes))]
    public async Task Save_WithAMistake_ExplainsItAndStoresNothing(
        string expected, Action<SettingsViewModel> makeMistake, Action<SettingsViewModel> correct)
    {
        SettingsViewModel viewModel = Create();
        makeMistake(viewModel);

        Assert.False(await viewModel.SaveAsync());
        Assert.Contains(expected, viewModel.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, _repository.SaveCount);

        correct(viewModel);
        Assert.True(await viewModel.SaveAsync());
        Assert.False(viewModel.HasError);
    }

    // Previously default values were loaded after a read error, and saving them overwrote everything.
    [Fact]
    public async Task Save_AfterAFailedLoad_OnlyShowsTheStoredValues()
    {
        _repository.Error = new SettingsException("Datei ist beschädigt");
        SettingsViewModel viewModel = Create();
        Assert.Contains("beschädigt", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.False(await viewModel.SaveAsync());

        // The file was repaired in the meantime.
        _repository.Error = null;
        Assert.False(await viewModel.SaveAsync());
        Assert.Equal(0, _repository.SaveCount);
        Assert.Equal("Hamburg", viewModel.Publishers.WeatherCity);
        Assert.False(viewModel.HasError);

        Assert.True(await viewModel.SaveAsync());
        Assert.Equal(Unusual, _repository.Stored);
    }

    // Previously write errors were only logged, and the window closed as if everything had been saved.
    [Fact]
    public async Task Save_WhenWritingFails_ShowsTheError()
    {
        SettingsViewModel viewModel = Create();
        List<string?> changed = [];
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _repository.Error = new SettingsException("Kein Speicherplatz");

        Assert.False(await viewModel.SaveAsync());

        Assert.Contains("Kein Speicherplatz", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(nameof(SettingsViewModel.HasError), changed);
    }

    // Previously an empty box was not compared. 2 to 1 seconds were saved, and the app refused to
    // start the next time. The stored waits are 2 and 8 seconds.
    [Theory]
    [InlineData(double.NaN, 1)]
    [InlineData(9, double.NaN)]
    public async Task Save_WithAnEmptyWaitingBox_ComparesTheValuesThatWouldBeSaved(double min, double max)
    {
        SettingsViewModel viewModel = Create();
        viewModel.Character.MinWait = min;
        viewModel.Character.MaxWait = max;

        Assert.False(await viewModel.SaveAsync());

        Assert.Equal(Strings.ErrorWaitingTimes, viewModel.ErrorMessage);
        Assert.Equal(0, _repository.SaveCount);
    }

    // Values that this window does not show are checked as well, with the rules of the start.
    [Fact]
    public async Task Save_WithValuesTheAppCannotStartWith_StoresNothing()
    {
        _repository.Stored = Unusual with { Focus = new FocusOptions { FocusMinutes = 0 } };
        SettingsViewModel viewModel = Create();

        Assert.False(await viewModel.SaveAsync());

        Assert.Contains(nameof(FocusOptions.FocusMinutes), viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.StartsWith("Die Einstellungen wurden nicht gespeichert", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(0, _repository.SaveCount);
    }

    // Previously saving here removed a rule that the notification window had added in the meantime.
    [Fact]
    public async Task Save_KeepsRulesOfTheNotificationWindow()
    {
        SettingsViewModel viewModel = Create();
        SenderRule added = new() { Source = "Backup", Mode = SenderMode.Muted };
        SenderRule changed = new() { Source = "Spam", Mode = SenderMode.Important };
        _repository.Stored = Unusual with
        {
            Notifications = Unusual.Notifications with { Rules = [Unusual.Notifications.Rules[0], changed, added] },
        };
        viewModel.Notifications.DisplaySeconds = 20;

        Assert.True(await viewModel.SaveAsync());

        Assert.Equal([Unusual.Notifications.Rules[0], changed, added], _repository.Stored.Notifications.Rules);
        Assert.Equal(20, _repository.Stored.Notifications.DisplaySeconds);
    }

    // For example, the lengths of the focus timer, which the timer window saves.
    [Fact]
    public async Task Save_KeepsChangesOfOtherWindows()
    {
        SettingsViewModel viewModel = Create();
        _repository.Stored = Unusual with { Focus = new FocusOptions { FocusMinutes = 33 } };

        Assert.True(await viewModel.SaveAsync());

        Assert.Equal(33, _repository.Stored.Focus.FocusMinutes);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("de", 1)]
    [InlineData("zh-Hans", 5)]
    // The app understands these too. Previously they were shown as the language of Windows, and
    // saving any other setting switched the app to it.
    [InlineData("de-DE", 1)]
    [InlineData("DE", 1)]
    [InlineData("zh-CN", 5)]
    // The app uses English for unknown languages, so this is what the window shows.
    [InlineData("unknown", 2)]
    public void Languages_AreShownInTheirOwnLanguage(string language, int expectedIndex)
    {
        _repository.Stored = Unusual with { General = new GeneralOptions { Language = language } };

        SettingsViewModel viewModel = Create();

        Assert.Equal(expectedIndex, viewModel.General.LanguageIndex);
        Assert.Equal(
            ["Sprache von Windows", "Deutsch", "English", "Français", "Español"],
            viewModel.General.Languages.Take(5));
        Assert.StartsWith("中文", viewModel.General.Languages[5], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, "")]
    [InlineData(0, "")]
    [InlineData(2, "en")]
    public async Task SelectedLanguage_IsSaved(int index, string expected)
    {
        SettingsViewModel viewModel = Create();
        viewModel.General.LanguageIndex = index;

        Assert.True(await viewModel.SaveAsync());

        Assert.Equal(expected, _repository.Stored.General.Language);
    }

    [Fact]
    public async Task NewCharacter_AppearsAfterARefreshAndKeepsTheSelection()
    {
        SettingsViewModel viewModel = Create();
        Assert.Equal("cat", viewModel.Character.Selected?.Id);
        Assert.Equal("custom", viewModel.Character.CustomFolder);

        _catalog.Ids.Add("custom:owl");
        viewModel.Character.Refresh();
        Assert.Equal(["duck", "cat", "custom:owl"], viewModel.Character.Characters.Select(item => item.Id));
        Assert.Equal("cat", viewModel.Character.Selected?.Id);

        viewModel.Character.Selected = viewModel.Character.Characters[2];
        Assert.True(await viewModel.SaveAsync());
        Assert.Equal("custom:owl", _repository.Stored.General.Character);
    }

    // The list clears its selection for a moment while its items are replaced.
    [Fact]
    public async Task WithoutASelection_TheCharacterStays()
    {
        SettingsViewModel viewModel = Create();
        viewModel.Character.Selected = null;

        Assert.True(await viewModel.SaveAsync());

        Assert.Equal("cat", _repository.Stored.General.Character);
    }

    [Fact]
    public async Task SenderRules_CanBeAddedChangedAndRemoved()
    {
        SettingsViewModel viewModel = Create();
        viewModel.Notifications.NewSource = " Kalender ";
        viewModel.Notifications.AddRuleCommand.Execute(null);
        Assert.Empty(viewModel.Notifications.NewSource);

        var rules = viewModel.Notifications.Rules;
        rules[1].RemoveCommand.Execute(rules[1]);
        rules[0].ModeIndex = (int)SenderMode.Normal;
        rules[0].DisplaySeconds = double.NaN;
        Assert.Equal(Enum.GetValues<SenderMode>().Length, rules[0].Modes.Distinct().Count());
        Assert.Contains("CI", rules[0].DeleteText, StringComparison.Ordinal);

        Assert.True(await viewModel.SaveAsync());
        Assert.Equal(
            [
                new SenderRule { Source = "CI" },
                new SenderRule { Source = "Kalender", Mode = SenderMode.Important },
            ],
            _repository.Stored.Notifications.Rules);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData(" ci ", false)]
    [InlineData("CI 2", true)]
    public void SenderRule_NeedsANewName(string source, bool canAdd)
    {
        SettingsViewModel viewModel = Create();

        viewModel.Notifications.NewSource = source;

        Assert.Equal(canAdd, viewModel.Notifications.AddRuleCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(5672, true, 5671)]
    [InlineData(5999, true, 5999)]
    [InlineData(5671, false, 5672)]
    public void Tls_SwitchesTheUsualPort(int port, bool useTls, int expected)
    {
        _repository.Stored = Unusual with { Broker = new BrokerOptions { Port = port, UseTls = !useTls } };
        SettingsViewModel viewModel = Create();
        Assert.Equal(port, viewModel.Broker.Port);

        viewModel.Broker.UseTls = useTls;

        Assert.Equal(expected, viewModel.Broker.Port);
    }

    [Theory]
    [InlineData("localhost", false, false, false)]
    [InlineData("rabbit", false, false, true)]
    [InlineData("rabbit", true, false, false)]
    [InlineData("rabbit", false, true, false)]
    public void UnencryptedConnection_CausesAWarning(
        string hostName, bool useTls, bool isAllowed, bool isUnencrypted)
    {
        _repository.Stored = Unusual with
        {
            Broker = new BrokerOptions { AllowUnencryptedNetwork = isAllowed },
        };
        SettingsViewModel viewModel = Create();
        List<string?> changed = [];
        viewModel.Broker.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.Broker.HostName = $"{hostName} ";
        viewModel.Broker.UseTls = useTls;

        Assert.Equal(isUnencrypted, viewModel.Broker.IsUnencrypted);
        Assert.Contains(nameof(viewModel.Broker.IsUnencrypted), changed);
    }

    [Fact]
    public async Task Autostart_IsOnlyChangedAfterItWasRead()
    {
        _autostart.IsEnabled = true;
        SettingsViewModel viewModel = Create();

        // Windows has not answered yet, so the switch still shows "off".
        Assert.True(await viewModel.SaveAsync());
        Assert.True(_autostart.IsEnabled);

        await viewModel.LoadAutostartAsync();
        Assert.True(viewModel.General.StartsWithWindows);
        Assert.True(await viewModel.SaveAsync());
        Assert.Equal(0, _autostart.Changes);

        viewModel.General.StartsWithWindows = false;
        Assert.True(await viewModel.SaveAsync());
        Assert.False(_autostart.IsEnabled);
    }

    // Users can turn it off in the Task Manager, and an app must not change that.
    [Fact]
    public async Task Autostart_WhenWindowsRefuses_ExplainsTheProblem()
    {
        _autostart.IsLocked = true;
        SettingsViewModel viewModel = Create();
        await viewModel.LoadAutostartAsync();

        viewModel.General.StartsWithWindows = true;

        Assert.False(await viewModel.SaveAsync());
        Assert.True(viewModel.HasError);
        Assert.False(viewModel.General.StartsWithWindows);
        Assert.Equal(1, _repository.SaveCount);
    }

    private SettingsViewModel Create() =>
        new(_repository, _catalog, _autostart, new ListLogger<SettingsViewModel>());

    private sealed class FakeAutostart : IAutostart
    {
        public bool IsEnabled { get; set; }

        public bool IsLocked { get; set; }

        public int Changes { get; private set; }

        public Task<bool> IsEnabledAsync() => Task.FromResult(IsEnabled);

        public Task<bool> SetEnabledAsync(bool isEnabled)
        {
            Changes++;
            if (!IsLocked)
                IsEnabled = isEnabled;

            return IsEnabledAsync();
        }
    }
}
