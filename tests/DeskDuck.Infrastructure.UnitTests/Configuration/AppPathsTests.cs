using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.UnitTests.Support;

namespace DeskDuck.Infrastructure.UnitTests.Configuration;

public sealed class AppPathsTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly AppPaths _paths;

    public AppPathsTests() =>
        _paths = AppPaths.Create(_directory.FullPath, _directory.GetFile("data"));

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Create_ReturnsAbsolutePaths()
    {
        AppPaths paths = AppPaths.Create("app", "data");

        Assert.True(Path.IsPathFullyQualified(paths.DefaultSettingsFile));
        Assert.True(Path.IsPathFullyQualified(paths.UserSettingsFile));
        Assert.True(Path.IsPathFullyQualified(paths.LogFile));
        Assert.True(Path.IsPathFullyQualified(paths.IncludedCharactersDirectory));
        Assert.True(Path.IsPathFullyQualified(paths.CustomCharactersDirectory));
    }

    // Previously the app copied all defaults. Improved ones then never reached existing users.
    [Fact]
    public void CreateDirectories_CreatesNoFiles()
    {
        _paths.CreateDirectories();
        _paths.CreateDirectories();

        Assert.True(Directory.Exists(_paths.CustomCharactersDirectory));
        Assert.Empty(Directory.GetFiles(_paths.DataDirectory, "*", SearchOption.AllDirectories));
    }

    // Test runs must not use the instance of the installed app.
    [Fact]
    public void InstanceName_DependsOnTheDataFolder()
    {
        string name = AppPaths.Create("app", "data").InstanceName;

        Assert.Equal(name, AppPaths.Create("other", Path.Combine("DATA", "..", "Data") + "/").InstanceName);
        Assert.NotEqual(name, AppPaths.Create("app", "data2").InstanceName);
        Assert.StartsWith("DeskDuck-", name, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateDefault_UsesTheInstalledFolderOrTheEnvironmentVariable()
    {
        string? before = Environment.GetEnvironmentVariable(AppPaths.DataDirectoryVariable);
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, null);
            AppPaths installed = AppPaths.CreateDefault();
            Assert.Equal("DeskDuck", installed.InstanceName);
            Assert.Equal("DeskDuck", Path.GetFileName(installed.DataDirectory));

            Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, _directory.FullPath);
            Assert.Equal(
                AppPaths.Create(AppContext.BaseDirectory, _directory.FullPath), AppPaths.CreateDefault());
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, before);
        }
    }
}
