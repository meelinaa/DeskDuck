using DeskDuck.Core.DependencyInjection;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Weather;
using DeskDuck.Infrastructure.Chat;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.Messaging;
using DeskDuck.Infrastructure.Settings;
using DeskDuck.Infrastructure.Weather;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DeskDuck.Infrastructure.DependencyInjection;

/// <summary>Registers the services of the infrastructure layer.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers RabbitMQ, Ollama, OpenWeatherMap and the settings file. Use it together with
    /// <see cref="CoreServiceCollectionExtensions.AddDeskDuckCore"/>.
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
        services.AddSingleton(paths);
        services.AddSingleton<ISettingsRepository, JsonSettingsRepository>();

        services.AddValidatedOptions<RabbitMqOptions>(configuration, RabbitMqOptions.SectionName);
        services.AddSingleton<IRabbitMqConnector, RabbitMqConnector>();
        services.AddSingleton<INotificationPublisher, RabbitMqNotificationPublisher>();
        services.AddHostedService<RabbitMqConsumerService>();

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
}
