using System.Reflection;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.LocalCommands;

namespace DeskDuck.ArchitectureTests;

/// <summary>
/// Protects the direction of the dependencies. Core does not know any other project. The Windows
/// projects are not checked here, because these tests also run on Linux. The tests of the
/// platform project check that one.
/// </summary>
public sealed class LayerTests
{
    private static readonly Assembly Core = typeof(IChatService).Assembly;
    private static readonly Assembly Infrastructure = typeof(AppPaths).Assembly;

    // A list of allowed names also catches new dependencies that nobody has thought of yet.
    private static readonly string[] AllowedInCore =
    [
        "System",

        // Part of .NET. Only there while the test coverage is measured, because coverlet adds it.
        "netstandard",
        "Microsoft.Extensions.",
        "CommunityToolkit.Mvvm",
        "Stateless",
    ];

    [Fact]
    public void Core_OnlyUsesNeutralLibraries()
    {
        IEnumerable<string> forbidden = GetReferences(Core)
            .Where(name => !Array.Exists(
                AllowedInCore, allowed => name.StartsWith(allowed, StringComparison.Ordinal)));

        Assert.Empty(forbidden);
    }

    [Fact]
    public void Infrastructure_UsesCoreButNoUserInterface()
    {
        string[] references = GetReferences(Infrastructure);

        Assert.Contains("DeskDuck.Core", references);
        Assert.DoesNotContain("DeskDuck", references);
        Assert.DoesNotContain(references, name =>
            name.StartsWith("Microsoft.UI", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.Windows", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.WinUI", StringComparison.Ordinal));
    }

    // Other layers only use the interfaces from Core, so the implementations can be replaced.
    [Fact]
    public void Infrastructure_HidesItsImplementations()
    {
        IEnumerable<string> unexpected = Infrastructure.GetExportedTypes()
            .Where(type => !(type.IsAbstract && type.IsSealed)
                && type != typeof(AppPaths)
                && type != typeof(LocalCommandClient)
                && !type.Name.EndsWith("Options", StringComparison.Ordinal))
            .Select(type => type.FullName!);

        Assert.Empty(unexpected);
    }

    private static string[] GetReferences(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(reference => reference.Name!)];
}
