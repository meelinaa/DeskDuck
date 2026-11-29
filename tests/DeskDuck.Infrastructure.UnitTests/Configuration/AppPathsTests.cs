using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.UnitTests.Support;

namespace DeskDuck.Infrastructure.UnitTests.Configuration;

public sealed class AppPathsTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly AppPaths _paths;

    public AppPathsTests()
    {
        _paths = AppPaths.Create(_directory.FullPath, _directory.GetFile("data"));
        File.WriteAllText(_paths.DefaultSettingsFile, "defaults");
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Create_ReturnsAbsolutePaths()
    {
        AppPaths paths = AppPaths.Create("app", "data");

        Assert.True(Path.IsPathFullyQualified(paths.DefaultSettingsFile));
        Assert.True(Path.IsPathFullyQualified(paths.UserSettingsFile));
        Assert.True(Path.IsPathFullyQualified(paths.LogFile));
    }

    [Fact]
    public void EnsureUserSettingsExist_OnTheFirstStart_CopiesTheDefaults()
    {
        _paths.EnsureUserSettingsExist();

        Assert.Equal("defaults", File.ReadAllText(_paths.UserSettingsFile));
    }

    [Fact]
    public void EnsureUserSettingsExist_KeepsExistingSettings()
    {
        _paths.EnsureUserSettingsExist();
        File.WriteAllText(_paths.UserSettingsFile, "mine");

        _paths.EnsureUserSettingsExist();

        Assert.Equal("mine", File.ReadAllText(_paths.UserSettingsFile));
    }
}
