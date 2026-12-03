using System.Text.Json.Nodes;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Weather;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.Settings;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Configuration;

namespace DeskDuck.Infrastructure.UnitTests.Settings;

public sealed class JsonSettingsRepositoryTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly FakeSecretProtector _protector = new();
    private readonly AppPaths _paths;
    private readonly JsonSettingsRepository _repository;

    public JsonSettingsRepositoryTests()
    {
        _paths = AppPaths.Create(
            Directory.CreateDirectory(_directory.GetFile("app")).FullName,
            Directory.CreateDirectory(_directory.GetFile("data")).FullName);
        _repository = new JsonSettingsRepository(_paths, _protector);
        File.WriteAllText(
            _paths.DefaultSettingsFile,
            """{"Duck":{"Speed":1.5,"MaxWaitSeconds":30},"RabbitMQ":{"Password":"deskduck"}}""");
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Load_WithoutUserSettings_ReturnsTheDefaults()
    {
        UserSettings settings = _repository.Load();

        // From the shipped file and from the code.
        Assert.Equal(1.5, settings.Duck.Speed);
        Assert.Equal("deskduck", settings.Broker.Password);
        Assert.Equal(new WeatherOptions(), settings.Publishers.Weather);
    }

    [Fact]
    public void Load_UserSettingsWinOverTheDefaults()
    {
        WriteUser("""{"Duck":{"Speed":4}}""");

        UserSettings settings = _repository.Load();

        Assert.Equal(4, settings.Duck.Speed);
        Assert.Equal(30, settings.Duck.MaxWaitSeconds);
    }

    // The configuration system accepts all of this, so the settings window must as well.
    [Fact]
    public void Load_AcceptsEverythingTheConfigurationSystemAccepts()
    {
        WriteUser("""
            {
              // a comment
              "duck": { "speed": "4", },
              "General": null,
            }
            """);

        UserSettings settings = _repository.Load();

        Assert.Equal(4, settings.Duck.Speed);
        Assert.NotNull(settings.General);
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"Duck":{"Speed":"fast"}}""")]
    [InlineData("""{"Duck":{},"duck":{}}""")]
    public void Load_WithAnInvalidFile_ReportsTheFile(string content)
    {
        WriteUser(content);

        SettingsException error = Assert.Throws<SettingsException>(() => _repository.Load());

        Assert.Contains(_paths.UserSettingsFile, error.Message, StringComparison.Ordinal);
    }

    // Previously a read error was followed by saving default values. This deleted the password,
    // the API key and the prompt, and without a password the app could not start anymore.
    [Theory]
    [InlineData("{ broken")]
    [InlineData("")]
    public void InvalidFile_IsNeverOverwritten(string content)
    {
        WriteUser(content);

        Assert.Throws<SettingsException>(() => _repository.Save(new UserSettings()));
        Assert.Throws<SettingsException>(_repository.Upgrade);

        Assert.Equal(content, File.ReadAllText(_paths.UserSettingsFile));
    }

    [Fact]
    public void Save_KeepsEverythingElse()
    {
        WriteUser("""
            {
              "Ollama": { "Prompt": "Du bist eine Ente – schön!" },
              "Custom": { "List": [1, 2] },
              "RabbitMQ": { "TlsServerName": "broker.local" },
              "Publishers": { "Future": { "Enabled": true } }
            }
            """);

        _repository.Save(_repository.Load() with { Duck = new DuckOptions { Speed = 9 } });

        JsonNode json = ReadUser();
        Assert.Equal(2, json["Custom"]!["List"]!.AsArray().Count);
        Assert.Equal("broker.local", (string?)json["RabbitMQ"]!["TlsServerName"]);
        Assert.True((bool)json["Publishers"]!["Future"]!["Enabled"]!);
        Assert.Equal(9, (double)json["Duck"]!["Speed"]!);
        Assert.Contains("schön", File.ReadAllText(_paths.UserSettingsFile), StringComparison.Ordinal);
    }

    // Previously the file contained a copy of all defaults. Improved defaults of a later version
    // then never reached existing users.
    [Fact]
    public void Save_OnlyStoresWhatDiffersFromTheDefaults()
    {
        _repository.Save(_repository.Load() with { General = new GeneralOptions { ShowCoordinates = false } });

        Assert.Equal("""{"General":{"ShowCoordinates":false}}""", ReadUser().ToJsonString());
    }

    [Fact]
    public void Save_WithTheDefaults_RemovesEarlierValues()
    {
        WriteUser("""{"Duck":{"Speed":9},"Notifications":{"Rules":[{"Source":"CI","Mode":"Muted"}]}}""");
        Assert.Equal(SenderMode.Muted, Assert.Single(_repository.Load().Notifications.Rules).Mode);

        _repository.Save(_repository.Load() with
        {
            Duck = new DuckOptions { Speed = 1.5, MaxWaitSeconds = 30 },
            Notifications = new NotificationOptions(),
        });

        Assert.Equal("{}", ReadUser().ToJsonString());
    }

    // Two keys that differ only in case would prevent the app from starting.
    [Fact]
    public void Save_WithADifferentSpelling_DoesNotDuplicateKeys()
    {
        WriteUser("""{"duck":{"speed":1}}""");

        _repository.Save(new UserSettings { Duck = new DuckOptions { Speed = 9 } });

        IConfiguration configuration = new ConfigurationBuilder().AddJsonFile(_paths.UserSettingsFile).Build();
        Assert.Equal("9", configuration["Duck:Speed"]);
    }

    [Fact]
    public void Save_AndLoad_ReturnTheSameSettings()
    {
        UserSettings settings = _repository.Load();
        settings = settings with
        {
            General = new GeneralOptions { ShowCoordinates = false, Language = "zh-Hans" },
            Duck = new DuckOptions { Speed = 7.25, MinWaitSeconds = 1, MaxWaitSeconds = 2 },
            Publishers = settings.Publishers with
            {
                Weather = settings.Publishers.Weather with { ApiKey = "key", OverrideCity = "Köln" },
            },
            Notifications = new NotificationOptions
            {
                Rules = [new SenderRule { Source = "CI", Mode = SenderMode.Important, DisplaySeconds = 5 }],
            },
            DoNotDisturb = settings.DoNotDisturb with { ScheduleStart = new TimeOnly(21, 30) },
            Broker = settings.Broker with { Password = "pass\"word", Enabled = false },
        };

        _repository.Save(settings);

        Assert.Equal(settings, _repository.Load());
    }

    // The app reads the same file with the configuration system. Both have to understand it.
    [Fact]
    public void Save_WritesValuesTheConfigurationSystemCanRead()
    {
        NotificationOptions notifications = new()
        {
            DisplaySeconds = 12,
            Rules = [new SenderRule { Source = "CI", Mode = SenderMode.Important, DisplaySeconds = 5 }],
        };
        UserSettings settings = _repository.Load();

        _repository.Save(settings with
        {
            Notifications = notifications,
            DoNotDisturb = settings.DoNotDisturb with { ScheduleStart = new TimeOnly(21, 30) },
        });

        IConfiguration configuration = new ConfigurationBuilder().AddJsonFile(_paths.UserSettingsFile).Build();
        Assert.Equal(notifications, configuration.GetSection("Notifications").Get<NotificationOptions>());
        Assert.Equal(
            new TimeOnly(21, 30),
            configuration.GetSection("DoNotDisturb").Get<Core.Features.DoNotDisturb.DoNotDisturbOptions>()?.ScheduleStart);
    }

    [Fact]
    public void Secrets_AreEncryptedInTheFile()
    {
        UserSettings settings = _repository.Load();

        _repository.Save(settings with
        {
            Publishers = settings.Publishers with
            {
                Weather = settings.Publishers.Weather with { ApiKey = "my-key" },
            },
            Broker = settings.Broker with { Password = "my-password" },
        });

        JsonNode json = ReadUser();
        Assert.Equal("locked:my-key", (string?)json["Publishers"]!["Weather"]!["ApiKey"]);
        Assert.Equal("locked:my-password", (string?)json["RabbitMQ"]!["Password"]);
        Assert.Equal("my-key", _repository.Load().Publishers.Weather.ApiKey);
        Assert.Equal("my-password", _repository.Load().Broker.Password);
    }

    // Previously such a password was stored as it was and could not be read anymore.
    [Fact]
    public void SecretThatLooksEncrypted_IsStillEncrypted()
    {
        _repository.Save(_repository.Load() with { Broker = new BrokerOptions { Password = "locked:abc" } });

        Assert.Equal("locked:locked:abc", (string?)ReadUser()["RabbitMQ"]!["Password"]);
        Assert.Equal("locked:abc", _repository.Load().Broker.Password);
    }

    // Previously the app ended instead of showing a message.
    [Fact]
    public void Save_WhenEncryptingFails_ReportsTheError()
    {
        WriteUser("""{"Duck":{"Speed":3}}""");
        _protector.ProtectError = new System.Security.Cryptography.CryptographicException("temporary profile");

        Assert.Throws<SettingsException>(
            () => _repository.Save(_repository.Load() with { Broker = new BrokerOptions { Password = "secret" } }));

        Assert.Equal("""{"Duck":{"Speed":3}}""", File.ReadAllText(_paths.UserSettingsFile));
    }

    [Fact]
    public void SecretOfAnotherComputer_IsEmpty()
    {
        WriteUser("""{"RabbitMQ":{"Password":"locked:x"}}""");
        _protector.IsForeign = true;

        Assert.Empty(_repository.Load().Broker.Password);
    }

    [Fact]
    public void EmptySecret_IsNotEncrypted()
    {
        _repository.Save(_repository.Load() with { Broker = new BrokerOptions { Password = "" } });

        Assert.Equal("", (string?)ReadUser()["RabbitMQ"]!["Password"]);
    }

    // On Linux, the command line can still read settings.
    [Fact]
    public void WithoutDataProtection_SecretsStayAsTheyAre()
    {
        _protector.IsAvailable = false;
        WriteUser("""{"RabbitMQ":{"Password":"mine"}}""");

        _repository.Upgrade();

        Assert.Equal("mine", (string?)ReadUser()["RabbitMQ"]!["Password"]);
    }

    [Fact]
    public void Upgrade_EncryptsSecretsAndRemovesTheCopiedDefaults()
    {
        WriteUser("""
            {
              "Duck": { "Speed": 1.5, "MaxWaitSeconds": 99 },
              "rabbitmq": { "hostname": "localhost", "password": "mine" },
              "Publishers": { "Weather": { "ApiKey": "key" } },
              "Custom": true
            }
            """);
        UserSettings before = _repository.Load();

        _repository.Upgrade();

        Assert.Equal(
            """{"Duck":{"MaxWaitSeconds":99},"rabbitmq":{"password":"locked:mine"},"Publishers":{"Weather":{"ApiKey":"locked:key"}},"Custom":true}""",
            ReadUser().ToJsonString());
        Assert.Equal(before, _repository.Load());
    }

    [Fact]
    public void Upgrade_KeepsSecretsThatAreAlreadyEncrypted()
    {
        WriteUser("""{"Duck":{"Speed":1.5},"RabbitMQ":{"Password":"locked:mine"}}""");

        _repository.Upgrade();

        Assert.Equal("""{"RabbitMQ":{"Password":"locked:mine"}}""", ReadUser().ToJsonString());
    }

    // Otherwise, the chat would stay German for all users of earlier versions.
    [Theory]
    [InlineData(JsonSettingsRepository.EarlierPrompt, false)]
    [InlineData("Du bist ein Pirat.", true)]
    [InlineData("", true)]
    public void Upgrade_OnlyRemovesTheIncludedPrompt(string prompt, bool isKept)
    {
        WriteUser(new JsonObject { ["Ollama"] = new JsonObject { ["Prompt"] = prompt } }.ToJsonString());

        _repository.Upgrade();

        Assert.Equal(isKept ? prompt : null, (string?)ReadUser()["Ollama"]?["Prompt"]);
    }

    // Writing the file at every start would also trigger a reload every time.
    [Fact]
    public void Upgrade_WithNothingToDo_DoesNotWriteTheFile()
    {
        const string Content = """{ "Duck": { "Speed": 4 } } // my comment""";
        WriteUser(Content);

        _repository.Upgrade();
        Assert.Equal(Content, File.ReadAllText(_paths.UserSettingsFile));

        File.Delete(_paths.UserSettingsFile);
        _repository.Upgrade();
        Assert.False(File.Exists(_paths.UserSettingsFile));
    }

    [Fact]
    public void Run_ReturnsTheProblemInsteadOfEndingTheApp()
    {
        Assert.Null(SettingsUpgrade.Run(_paths));

        WriteUser("{ broken");
        Assert.IsType<SettingsException>(SettingsUpgrade.Run(_paths));
    }

    [Fact]
    public void Save_CreatesAMissingFileAndLeavesNoTemporaryFile()
    {
        Directory.Delete(_paths.DataDirectory);

        _repository.Save(new UserSettings());

        Assert.Equal([_paths.UserSettingsFile], Directory.GetFiles(_paths.DataDirectory));
    }

    // Previously this error was swallowed, and the window closed as if everything had been saved.
    [Fact]
    public void Save_WhenTheFileCannotBeReplaced_ReportsTheErrorAndCleansUp()
    {
        // A folder with the same name makes writing fail on every operating system.
        Directory.CreateDirectory(_paths.UserSettingsFile);

        Assert.Throws<SettingsException>(() => _repository.Save(new UserSettings()));

        Assert.False(File.Exists(_paths.UserSettingsFile + ".tmp"));
    }

    [Fact]
    public async Task Save_TriggersTheAutomaticReload()
    {
        WriteUser("""{"Duck":{"Speed":1}}""");
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddJsonFile(_paths.UserSettingsFile, optional: false, reloadOnChange: true)
            .Build();
        using IDisposable disposable = (IDisposable)configuration;
        TaskCompletionSource reloaded = new();
        using IDisposable registration = configuration.GetReloadToken()
            .RegisterChangeCallback(_ => reloaded.TrySetResult(), null);

        _repository.Save(new UserSettings { Duck = new DuckOptions { Speed = 9 } });

        await reloaded.Task.WaitAsync(Wait.Timeout);
        Assert.Equal("9", configuration["Duck:Speed"]);
    }

    private JsonNode ReadUser() => JsonNode.Parse(File.ReadAllText(_paths.UserSettingsFile))!;

    private void WriteUser(string json) => File.WriteAllText(_paths.UserSettingsFile, json);
}
