using DeskDuck.Core.Common;
using DeskDuck.Core.DependencyInjection;
using DeskDuck.Core.Features.Characters;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Reminders;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Weather;
using DeskDuck.Infrastructure.Characters;
using DeskDuck.Infrastructure.Chat;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.LocalCommands;
using DeskDuck.Infrastructure.Messaging;
using DeskDuck.Infrastructure.Settings;
using DeskDuck.Infrastructure.Storage;
using DeskDuck.Infrastructure.Weather;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskDuck.Infrastructure.DependencyInjection;

/// <summary>Registers the services of the infrastructure layer.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers RabbitMQ, Ollama, OpenWeatherMap, the stored files and the requests from other
    /// programs. Use it together with <see cref="CoreServiceCollectionExtensions.AddDeskDuckCore"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the options are bound to.</param>
    /// <param name="paths">The files used by the application.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddDeskDuckInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        AppPaths paths)
    {
        services.AddBroker(configuration);
        services.AddSingleton<IPostConfigureOptions<WeatherOptions>>(
            provider => provider.GetRequiredService<SecretDecryption>());

        services.AddSingleton(paths);
        services.AddSingleton<ISettingsRepository, JsonSettingsRepository>();
        services.AddSingleton<ICharacterCatalog, FileCharacterCatalog>();
        services.AddDocument<BrokerDocument>("broker.json");
        services.AddDocument<NotificationHistoryDocument>("notifications.json");
        services.AddDocument<DoNotDisturbDocument>("do-not-disturb.json");
        services.AddDocument<ReminderDocument>("reminders.json");
        services.AddDocument<ChatDocument>("chats.json");

        services.AddHostedService<SecretWarning>();
        services.AddHostedService<RabbitMqConsumerService>();
        services.AddHostedService<LocalCommandServer>();

        services.AddValidatedOptions<OllamaOptions>(configuration, OllamaOptions.SectionName);
        services.AddHttpClient(
            OllamaChatService.HttpClientName,
            client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddSingleton<IChatService, OllamaChatService>();

        services.AddHttpClient(
                OpenWeatherMapClient.HttpClientName,
                client => client.BaseAddress = OpenWeatherMapClient.BaseAddress)
            .AddStandardResilienceHandler();
        services.AddSingleton<IWeatherClient, OpenWeatherMapClient>();

        return services;
    }

    /// <summary>
    /// Registers only what is needed to send notifications with RabbitMQ, for example for the
    /// command line.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the options are bound to.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddDeskDuckPublisher(
        this IServiceCollection services,
        IConfiguration configuration) =>
        services
            .AddDeskDuckCommon()
            .AddBroker(configuration)
            .AddSingleton<INotificationPublisher, RabbitMqNotificationPublisher>();

    private static IServiceCollection AddBroker(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton<ISecretProtector, SecretProtector>();
        services.TryAddSingleton<SecretDecryption>();
        services.AddSingleton<IPostConfigureOptions<BrokerOptions>>(
            provider => provider.GetRequiredService<SecretDecryption>());

        services.AddValidatedOptions<BrokerOptions>(configuration, BrokerOptions.SectionName);
        services.AddSingleton<IRabbitMqConnector, RabbitMqConnector>();
        return services;
    }

    private static void AddDocument<TDocument>(this IServiceCollection services, string fileName)
        where TDocument : class, new() =>
        services.AddSingleton<IDocumentStore<TDocument>>(provider => new JsonDocumentStore<TDocument>(
            provider.GetRequiredService<AppPaths>(),
            fileName,
            provider.GetRequiredService<ILogger<JsonDocumentStore<TDocument>>>()));
}
