using DeskDuck.Core.Common;
using DeskDuck.Core.Features.Characters;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.LocalCommands;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Reminders;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace DeskDuck.Core.DependencyInjection;

/// <summary>Registers the services of the core layer.</summary>
public static class CoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers view models, notifications, movement and the background services. The host also
    /// has to register the ports, which the other projects implement.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the options are bound to.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddDeskDuckCore(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDeskDuckCommon();

        services.AddValidatedOptions<GeneralOptions>(configuration, GeneralOptions.SectionName);
        services.AddValidatedOptions<DuckOptions>(configuration, DuckOptions.SectionName);
        services.AddValidatedOptions<NotificationOptions>(configuration, NotificationOptions.SectionName);
        services.AddValidatedOptions<DoNotDisturbOptions>(configuration, DoNotDisturbOptions.SectionName);
        services.AddValidatedOptions<FocusOptions>(configuration, FocusOptions.SectionName);
        services.AddValidatedOptions<HotkeyOptions>(configuration, HotkeyOptions.SectionName);
        services.AddValidatedOptions<ChatOptions>(configuration, ChatOptions.SectionName);
        services.AddValidatedOptions<SystemMonitorOptions>(configuration, SystemMonitorOptions.SectionName);
        services.AddValidatedOptions<WeatherOptions>(configuration, WeatherOptions.SectionName);

        services.AddSingleton<NotificationHistory>();
        services.AddSingleton<INotificationCenter, NotificationCenter>();
        services.AddSingleton<IDuckMovementController, DuckMovementController>();
        services.AddSingleton<FocusTimer>();
        services.AddSingleton<ChatHistory>();
        services.AddSingleton<AppMenu>();
        services.AddSingleton<LocalRequestHandler>();
        services.AddSingleton<CharacterViewModel>();
        services.AddSingleton<SpeechBubbleViewModel>();
        services.AddSingleton<FocusCountdownViewModel>();

        services.AddSingleton<IChatTool, BatteryTool>();
        services.AddSingleton<IChatTool, SystemLoadTool>();
        services.AddSingleton<IChatTool, WeatherTool>();

        services.AddFactory<ChatViewModel>();
        services.AddFactory<HistoryViewModel>();
        services.AddFactory<FocusViewModel>();
        services.AddFactory<RemindersViewModel>();
        services.AddFactory<SettingsViewModel>();

        services.AddHostedSingleton<IDoNotDisturb, DoNotDisturbService>();
        services.AddHostedSingleton<IReminders, ReminderService>();
        services.AddHostedService<SystemMonitorService>();
        services.AddHostedService<WeatherService>();

        return services;
    }

    /// <summary>Registers the clock and the live options. Can be called more than once.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddDeskDuckCommon(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(typeof(LiveOptions<>));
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

    /// <summary>Registers one instance as a background service and as the interface other services use.</summary>
    private static void AddHostedSingleton<TInterface, TService>(this IServiceCollection services)
        where TInterface : class
        where TService : class, TInterface, IHostedService
    {
        services.AddSingleton<TService>();
        services.AddSingleton<TInterface>(provider => provider.GetRequiredService<TService>());
        services.AddHostedService(provider => provider.GetRequiredService<TService>());
    }

    /// <summary>
    /// Registers a factory for view models that live as long as their window. A plain transient
    /// registration would keep every disposable view model in memory until the application ends.
    /// </summary>
    private static void AddFactory<T>(this IServiceCollection services)
        where T : class =>
        services.AddSingleton<Func<T>>(provider => () => ActivatorUtilities.CreateInstance<T>(provider));
}
