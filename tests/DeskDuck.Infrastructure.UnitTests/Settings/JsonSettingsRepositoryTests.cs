using System.Text.Json.Nodes;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.Settings;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Configuration;

namespace DeskDuck.Infrastructure.UnitTests.Settings;

public sealed class JsonSettingsRepositoryTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly AppPaths _paths;
    private readonly JsonSettingsRepository _repository;

    public JsonSettingsRepositoryTests()
    {
        _paths = AppPaths.Create(
            Directory.CreateDirectory(_directory.GetFile("app")).FullName,
            Directory.CreateDirectory(_directory.GetFile("data")).FullName);
        _repository = new JsonSettingsRepository(_paths);
        WriteDefaults("""{"Duck":{"Speed":1.5,"MaxWaitSeconds":30}}""");
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Load_WithoutUserSettings_ReturnsTheShippedDefaults()
    {
        UserSettings settings = _repository.Load();

        Assert.Equal(1.5, settings.Duck.Speed);
        Assert.Equal(30, settings.Duck.MaxWaitSeconds);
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
    public void Save_WithAnInvalidFile_DoesNotOverwriteIt(string content)
    {
        WriteUser(content);

        Assert.Throws<SettingsException>(() => _repository.Save(new UserSettings()));

        Assert.Equal(content, File.ReadAllText(_paths.UserSettingsFile));
    }

    [Fact]
    public void Save_KeepsEverythingElse()
    {
        WriteUser("""
            {
              "RabbitMQ": { "Password": "secret" },
              "Ollama": { "Prompt": "Du bist eine Ente – schön!" },
              "Custom": { "List": [1, 2] },
              "Publishers": { "Future": { "Enabled": true } }
            }
            """);

        _repository.Save(new UserSettings { Duck = new DuckOptions { Speed = 9 } });

        string text = File.ReadAllText(_paths.UserSettingsFile);
        JsonNode json = JsonNode.Parse(text)!;
        Assert.Equal("secret", (string?)json["RabbitMQ"]!["Password"]);
        Assert.Equal(2, json["Custom"]!["List"]!.AsArray().Count);
        Assert.True((bool)json["Publishers"]!["Future"]!["Enabled"]!);
        Assert.Equal(9, (double)json["Duck"]!["Speed"]!);
        Assert.Contains("schön", text, StringComparison.Ordinal);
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
            General = new GeneralOptions { ShowCoordinates = false },
            Duck = new DuckOptions { Speed = 7.25, MinWaitSeconds = 1, MaxWaitSeconds = 2 },
            Publishers = settings.Publishers with
            {
                Weather = settings.Publishers.Weather with { ApiKey = "key", OverrideCity = "Köln" },
            },
        };

        _repository.Save(settings);

        Assert.Equal(settings, _repository.Load());
    }

    [Fact]
    public void Save_CreatesAMissingFileAndLeavesNoTemporaryFile()
    {
        Directory.Delete(Path.GetDirectoryName(_paths.UserSettingsFile)!);

        _repository.Save(new UserSettings());

        string file = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(_paths.UserSettingsFile)!));
        Assert.Equal(_paths.UserSettingsFile, file);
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

    private void WriteDefaults(string json) => File.WriteAllText(_paths.DefaultSettingsFile, json);

    private void WriteUser(string json) => File.WriteAllText(_paths.UserSettingsFile, json);
}
