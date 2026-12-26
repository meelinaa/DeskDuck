using System.Xml.Linq;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace DeskDuck.Platform.Tests;

public sealed class PlatformTests
{
    private static readonly XDocument Manifest =
        XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Package.appxmanifest"));

    [Fact]
    public async Task Services_ReturnRealValues()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddDeskDuckPlatform()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
        ISystemMetricsProvider metrics = provider.GetRequiredService<ISystemMetricsProvider>();

        Assert.InRange(Assert.NotNull(metrics.GetRamUsage()), 1, 100);
        Assert.InRange(Assert.NotNull(await metrics.GetCpuUsageAsync(CancellationToken.None)), 0, 100);
        if (metrics.GetBattery() is { } battery)
            Assert.InRange(battery.Percent, 0, 100);

        IFullScreenDetector detector = provider.GetRequiredService<IFullScreenDetector>();
        Assert.Equal(detector.IsFullScreen(), detector.IsFullScreen());
        Assert.IsType<RegistryAutostart>(provider.GetRequiredService<IAutostart>());
    }

    [Fact]
    public void SingleInstance_OnlyAcceptsTheFirstOne()
    {
        string name = $"DeskDuck.Tests.{Guid.NewGuid():N}";
        using (SingleInstance first = new(name))
        using (SingleInstance second = new(name))
        using (SingleInstance other = new($"{name}.Other"))
        {
            Assert.True(first.IsFirst);
            Assert.False(second.IsFirst);
            Assert.True(other.IsFirst);
        }

        using SingleInstance next = new(name);
        Assert.True(next.IsFirst);
    }

    // Otherwise, these functions could not be tested without the whole user interface.
    [Fact]
    public void Platform_DoesNotUseTheUserInterface()
    {
        string[] references =
            [.. typeof(TrayIcon).Assembly.GetReferencedAssemblies().Select(reference => reference.Name!)];

        Assert.Contains("DeskDuck.Core", references);
        Assert.DoesNotContain("DeskDuck.Infrastructure", references);
        Assert.DoesNotContain(references, name =>
            name.StartsWith("Microsoft.UI", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.WinUI", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.Windows.App", StringComparison.Ordinal));
    }

    // Previously the name of the Windows account of the author was in the public package.
    [Fact]
    public void Package_NamesThePublicNameOfTheAuthor()
    {
        XElement identity = Assert.Single(Manifest.Descendants(), element => element.Name.LocalName == "Identity");
        XElement publisher = Assert.Single(Manifest.Descendants(), element => element.Name.LocalName == "PublisherDisplayName");

        Assert.Equal("CN=meelinaa", (string?)identity.Attribute("Publisher"));
        Assert.Equal("meelinaa", publisher.Value);
    }

    // The app can close its window twice while it ends.
    [Fact]
    public void TrayIcon_AfterDispose_StaysRemoved()
    {
        using TestWindow window = new();
        TrayIcon icon = new(window.Handle, "missing.ico", "DeskDuck test", (_, _) => { });

        icon.Dispose();
        icon.Dispose();
        icon.Handle(new WindowMessage(NativeMethods.RegisterWindowMessage("TaskbarCreated"), 0, 0));

        Assert.False(icon.IsVisible);
    }

    [Fact]
    public void Package_DeclaresTheAutomaticStartThatTheCodeUses()
    {
        XElement task = Assert.Single(Manifest.Descendants(), element => element.Name.LocalName == "StartupTask");

        Assert.Equal(PackageAutostart.TaskId, (string?)task.Attribute("TaskId"));

        // Only the user may turn it on.
        Assert.Equal("false", (string?)task.Attribute("Enabled"));
    }

    [Fact]
    public void Package_ListsAllLanguages() => Assert.Equal(
        AppLanguage.Available.Order(StringComparer.Ordinal),
        Manifest.Descendants()
            .Where(element => element.Name.LocalName == "Resource")
            .Select(element => (string)element.Attribute("Language")!)
            .Order(StringComparer.Ordinal));

    // Previously the package asked for access to the AI models of Windows without using them.
    [Fact]
    public void Package_OnlyAsksForWhatItNeeds() => Assert.Equal(
        ["runFullTrust"],
        Manifest.Descendants()
            .Where(element => element.Name.LocalName == "Capability")
            .Select(element => (string)element.Attribute("Name")!));
}
