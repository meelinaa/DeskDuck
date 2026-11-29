using CommunityToolkit.Mvvm.Messaging;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DeskDuck.Core.DependencyInjection;

/// <summary>Registers the services of the core layer.</summary>
public static class CoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers view models, movement and publishers. The host also has to register the ports:
    /// chat service, notification publisher, weather client, system metrics, settings repository
    /// and window manager.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the options are bound to.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddDeskDuckCore(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(typeof(LiveOptions<>));
        services.TryAddSingleton<IMessenger>(WeakReferenceMessenger.Default);

        services.AddValidatedOptions<GeneralOptions>(configuration, GeneralOptions.SectionName);
        services.AddValidatedOptions<DuckOptions>(configuration, DuckOptions.SectionName);
        services.AddValidatedOptions<SystemMonitorOptions>(configuration, SystemMonitorOptions.SectionName);
        services.AddValidatedOptions<WeatherOptions>(configuration, WeatherOptions.SectionName);

        services.AddSingleton<IDuckMovementController, DuckMovementController>();
        services.AddSingleton<MainViewModel>();
        services.AddFactory<ChatViewModel>();
        services.AddFactory<SettingsViewModel>();

        services.AddHostedService<SystemMonitorService>();
        services.AddHostedService<WeatherService>();

        return services;
    }

    /// <summary>Binds options to a section and validates them when the application starts.</summary>
    /// <typeparam name="TOptions">The options type.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="sectionName">The section to bind.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddValidatedOptions<TOptions>(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName)
        where TOptions : class
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<TOptions>()
            .Bind(configuration.GetSection(sectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }

    /// <summary>
    /// Registers a factory for view models that live as long as their window. A plain transient
    /// registration would keep every disposable view model in memory until the application ends.
    /// </summary>
    private static void AddFactory<T>(this IServiceCollection services)
        where T : class =>
        services.AddSingleton<Func<T>>(provider => () => ActivatorUtilities.CreateInstance<T>(provider));
}
