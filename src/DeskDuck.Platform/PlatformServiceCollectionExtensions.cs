using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Features.SystemMonitor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Platform;

/// <summary>Registers the Windows functions.</summary>
public static class PlatformServiceCollectionExtensions
{
    private const int NoPackage = 15700;

    /// <summary>Registers system values, full-screen detection and the automatic start.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddDeskDuckPlatform(this IServiceCollection services) => services
        .AddSingleton<ISystemMetricsProvider, WindowsSystemMetricsProvider>()
        .AddSingleton<IFullScreenDetector, FullScreenDetector>()
        .AddSingleton(CreateAutostart);

    private static IAutostart CreateAutostart(IServiceProvider provider)
    {
        uint length = 0;
        return NativeMethods.GetCurrentPackageFullName(ref length, 0) == NoPackage
            ? new RegistryAutostart(provider.GetRequiredService<ILogger<RegistryAutostart>>())
            : new PackageAutostart();
    }
}
