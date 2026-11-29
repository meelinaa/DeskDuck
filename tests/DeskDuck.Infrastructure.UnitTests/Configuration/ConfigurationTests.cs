using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.UnitTests.Support;
using Microsoft.Extensions.Configuration;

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
}
