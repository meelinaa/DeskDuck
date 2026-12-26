namespace DeskDuck.Infrastructure.UnitTests.Support;

/// <summary>An empty folder that is deleted after the test.</summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public string FullPath { get; } = Directory.CreateTempSubdirectory("deskduck-tests-").FullName;

    public string GetFile(string name) => Path.Combine(FullPath, name);

    public void Dispose() => Directory.Delete(FullPath, recursive: true);
}
