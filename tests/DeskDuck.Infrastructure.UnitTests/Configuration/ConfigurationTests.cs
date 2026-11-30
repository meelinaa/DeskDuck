using System.Collections.Concurrent;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace DeskDuck.Infrastructure.UnitTests.Configuration;

public sealed class ConfigurationTests : IDisposable
{
    private const string Variable = ConfigurationBuilderExtensions.EnvironmentVariablePrefix + "Order__Environment";

    private readonly TemporaryDirectory _directory = new();

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Variable, null);
        _directory.Dispose();
    }

    // Previously the settings file came last and replaced environment variables and user secrets.
    [Fact]
    public void LaterSources_WinOverEarlierOnes()
    {
        AppPaths paths = AppPaths.Create(_directory.FullPath, _directory.GetFile("data"));
        Directory.CreateDirectory(_directory.GetFile("data"));
        File.WriteAllText(
            paths.DefaultSettingsFile,
            """{"Order":{"Default":"default","User":"default","Environment":"default"}}""");
        File.WriteAllText(
            paths.UserSettingsFile,
            """{"Order":{"User":"user","Environment":"user"}}""");
        Environment.SetEnvironmentVariable(Variable, "environment");

        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddDeskDuckConfiguration(paths, typeof(ConfigurationTests).Assembly)
            .Build();
        using IDisposable disposable = (IDisposable)configuration;

        Assert.Equal("default", configuration["Order:Default"]);
        Assert.Equal("user", configuration["Order:User"]);
        Assert.Equal("environment", configuration["Order:Environment"]);
    }

    // A reload would pass the shipped defaults, including the password, to all services.
    [Fact]
    public async Task BrokenUserSettings_WhileRunning_AreReportedButNotApplied()
    {
        ConcurrentQueue<Exception> errors = new();
        int reloads = 0;
        AppPaths paths = CreateFiles();
        IConfigurationRoot configuration = Build(paths, errors);
        using IDisposable disposable = (IDisposable)configuration;
        using IDisposable registration = ChangeToken.OnChange(
            configuration.GetReloadToken, () => { Interlocked.Increment(ref reloads); });

        await File.WriteAllTextAsync(paths.UserSettingsFile, "{ broken");
        await Wait.UntilAsync(() => !errors.IsEmpty, "the error was reported");
        await Task.Delay(500);

        Assert.All(errors, error => Assert.IsType<InvalidDataException>(error));
        Assert.Equal(0, Volatile.Read(ref reloads));
    }

    // Before .NET 11, only invalid content was reported, but not a file that cannot be opened.
    [Fact]
    public async Task LockedUserSettings_WhileRunning_AreReported()
    {
        ConcurrentQueue<Exception> errors = new();
        AppPaths paths = CreateFiles();
        using IDisposable disposable = (IDisposable)Build(paths, errors);

        await using FileStream locked = new(
            paths.UserSettingsFile, FileMode.Create, FileAccess.Write, FileShare.None);
        await locked.WriteAsync("{}"u8.ToArray());
        await locked.FlushAsync();

        await Wait.UntilAsync(() => !errors.IsEmpty, "the error was reported");
        Assert.Contains(errors, error => error is IOException);
    }

    private static IConfigurationRoot Build(AppPaths paths, ConcurrentQueue<Exception> errors) =>
        new ConfigurationBuilder()
            .AddDeskDuckConfiguration(paths, typeof(ConfigurationTests).Assembly, errors.Enqueue)
            .Build();

    private AppPaths CreateFiles()
    {
        AppPaths paths = AppPaths.Create(_directory.FullPath, _directory.GetFile("data"));
        Directory.CreateDirectory(_directory.GetFile("data"));
        File.WriteAllText(paths.DefaultSettingsFile, """{"Key":"default"}""");
        File.WriteAllText(paths.UserSettingsFile, """{"Key":"user"}""");
        return paths;
    }
}
