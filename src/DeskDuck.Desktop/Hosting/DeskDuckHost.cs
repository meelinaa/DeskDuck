using DeskDuck.Core.DependencyInjection;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Desktop.Features.Shell;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.DependencyInjection;
using DeskDuck.Infrastructure.Settings;
using DeskDuck.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace DeskDuck.Desktop.Hosting;

/// <summary>The composition root: connects all layers.</summary>
internal static class DeskDuckHost
{
    /// <summary>Builds the host with configuration, logging and all services.</summary>
    /// <param name="paths">The files used by the application.</param>
    public static IHost Build(AppPaths paths)
    {
        paths.CreateDirectories();

        if (SettingsUpgrade.Run(paths) is { } error)
            Log.Warning(error, "The settings file could not be updated");

        // Without the defaults, the app only reads its own configuration sources. The defaults
        // would also load an appsettings.json from whatever folder the app was started in.
        HostApplicationBuilder builder = new(new HostApplicationBuilderSettings
        {
            ApplicationName = "DeskDuck",
            ContentRootPath = AppContext.BaseDirectory,
            DisableDefaults = true,
        });

        builder.Configuration.AddDeskDuckConfiguration(
            paths,
            typeof(DeskDuckHost).Assembly,
            exception => Log.Warning(exception, "The settings file could not be read"));

        // Finds missing registrations when the app starts, not when a feature is first used.
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        }));

        builder.Services
            .AddSerilog()
            .Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(5))
            .AddDeskDuckInfrastructure(builder.Configuration, paths)
            .AddDeskDuckPlatform()
            .AddDeskDuckCore(builder.Configuration)
            .AddSingleton<AppShell>()
            .AddSingleton<IAppShell>(provider => provider.GetRequiredService<AppShell>())
            .AddSingleton<ShellIntegrationFactory>()
            .AddSingleton<CharacterWindow>();

        return builder.Build();
    }
}
