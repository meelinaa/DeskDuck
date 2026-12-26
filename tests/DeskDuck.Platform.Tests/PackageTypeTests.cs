using System.Diagnostics;
using System.Text.Json;

namespace DeskDuck.Platform.Tests;

// Visual Studio once built a package for both debug profiles. "DeskDuck (Unpackaged)" starts the
// .exe without one, so the app ended at once with REGDB_E_CLASSNOTREG. These tests ask MSBuild
// what it builds, as Visual Studio and the command line would call it.
public sealed class PackageTypeTests
{
    private static readonly string Root = FindRoot();
    private static readonly string Desktop = Path.Combine(Root, "src", "DeskDuck.Desktop");

    [Fact]
    public async Task VisualStudio_BuildsWhatTheChosenProfileStarts()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        using JsonDocument settings = JsonDocument.Parse(await File.ReadAllTextAsync(
            Path.Combine(Desktop, "Properties", "launchSettings.json"), cancellation));
        (string Name, string Expected)[] profiles =
        [
            .. settings.RootElement.GetProperty("profiles").EnumerateObject().Select(profile => (
                profile.Name,
                profile.Value.GetProperty("commandName").GetString() switch
                {
                    // Visual Studio installs a package and starts it.
                    "MsixPackage" => "MSIX",
                    // Visual Studio starts the .exe directly.
                    "Project" => "None",
                    var other => throw new InvalidOperationException($"Unknown kind of profile: {other}"),
                })),
        ];
        Assert.Equal(["MSIX", "None"], profiles.Select(profile => profile.Expected).Order(StringComparer.Ordinal));

        Task<string>[] evaluations =
        [
            .. profiles.Select(profile => GetPackageTypeInVisualStudioAsync(profile.Name, cancellation)),
            // Before a profile is chosen, Visual Studio uses the first one.
            GetPackageTypeInVisualStudioAsync("", cancellation),
        ];

        string[] actual = await Task.WhenAll(evaluations);

        Assert.Equal([.. profiles.Select(profile => profile.Expected), profiles[0].Expected], actual);
    }

    [Fact]
    public async Task CommandLine_BuildsWithoutPackageUnlessAsked()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;

        string[] actual = await Task.WhenAll(
            GetPackageTypeAsync(cancellation),
            GetPackageTypeAsync(cancellation, "-p:WindowsPackageType=MSIX"));

        Assert.Equal(["None", "MSIX"], actual);
    }

    private static Task<string> GetPackageTypeInVisualStudioAsync(string profile, CancellationToken cancellation) =>
        GetPackageTypeAsync(cancellation, "-p:BuildingInsideVisualStudio=true", $"-p:ActiveDebugProfile={profile}");

    /// <summary>Evaluates the project without building it. This needs a restore.</summary>
    private static async Task<string> GetPackageTypeAsync(CancellationToken cancellation, params string[] properties)
    {
        ProcessStartInfo start = new(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        string[] arguments =
        [
            "msbuild", Path.Combine(Desktop, "DeskDuck.Desktop.csproj"), "-nologo", "-nodeReuse:false",
            "-p:Configuration=Debug", "-p:Platform=x64", .. properties, "-getProperty:WindowsPackageType",
        ];
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);

        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync(cancellation);
        Task<string> errors = process.StandardError.ReadToEndAsync(cancellation);
        await process.WaitForExitAsync(cancellation);

        string result = (await output).Trim();
        Assert.True(
            process.ExitCode == 0 && result.Length > 0,
            $"MSBuild failed with {string.Join(' ', properties)}. Restore the solution first.\n{result}\n{await errors}");
        return result;
    }

    private static string FindRoot()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DeskDuck.slnx")))
            root = root.Parent;

        return root?.FullName ?? throw new DirectoryNotFoundException("The tests must run inside the repository.");
    }
}
