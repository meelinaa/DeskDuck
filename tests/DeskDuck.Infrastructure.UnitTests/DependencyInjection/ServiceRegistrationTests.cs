using System.Net;
using DeskDuck.Core.DependencyInjection;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;
using DeskDuck.Infrastructure.Chat;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.DependencyInjection;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.Infrastructure.Weather;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace DeskDuck.Infrastructure.UnitTests.DependencyInjection;

public sealed class ServiceRegistrationTests
{
    [Fact]
    public async Task AllServices_CanBeCreatedWithTheShippedSettings()
    {
        await using ServiceProvider provider = CreateServices().BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);

        Assert.Equal(3, provider.GetServices<IHostedService>().Count());
        Assert.NotNull(provider.GetRequiredService<MainViewModel>());
        Assert.NotNull(provider.GetRequiredService<IDuckMovementController>());
        Assert.NotNull(provider.GetRequiredService<ISettingsRepository>());
        Assert.NotNull(provider.GetRequiredService<IChatService>());
    }

    // Disposable view models from a plain transient registration would stay in memory until the app ends.
    [Fact]
    public async Task ViewModelFactories_CreateANewInstanceForEachWindow()
    {
        await using ServiceProvider provider = CreateServices().BuildServiceProvider();
        Func<ChatViewModel> create = provider.GetRequiredService<Func<ChatViewModel>>();

        using ChatViewModel first = create();
        using ChatViewModel second = create();

        Assert.NotSame(first, second);
        Assert.Null(provider.GetService<ChatViewModel>());
    }

    [Theory]
    [InlineData("RabbitMQ:Password", "")]
    [InlineData("RabbitMQ:Port", "0")]
    [InlineData("RabbitMQ:Port", "70000")]
    [InlineData("RabbitMQ:QueueName", "")]
    [InlineData("Ollama:Url", "not a url")]
    [InlineData("Ollama:Url", "http://")]
    [InlineData("Ollama:Url", "http://bad host")]
    [InlineData("Ollama:Url", "ftp://localhost")]
    [InlineData("Ollama:Model", "")]
    [InlineData("Duck:Speed", "0")]
    [InlineData("Duck:MinWaitSeconds", "999")]
    [InlineData("Publishers:SystemMonitor:CheckIntervalSeconds", "0")]
    [InlineData("Publishers:SystemMonitor:BatteryWarningThresholdPercent", "101")]
    [InlineData("Publishers:Weather:IntervalMinutes", "0")]
    [InlineData("Publishers:Weather:DefaultCity", "")]
    public async Task InvalidSettings_AreFoundAtStartup(string key, string value)
    {
        await using ServiceProvider provider = CreateServices((key, value)).BuildServiceProvider();

        await Assert.ThrowsAsync<OptionsValidationException>(() => provider
            .GetRequiredService<IAsyncStartupValidator>()
            .ValidateAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ApiKey_NeverAppearsInTheLogs()
    {
        using RecordingLoggerProvider logs = new();
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.ReturningJson("{}", HttpStatusCode.Unauthorized);
        IServiceCollection services = CreateServices();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        services.AddHttpClient(OpenWeatherMapClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        await using ServiceProvider provider = services.BuildServiceProvider();

        WeatherResult result = await provider
            .GetRequiredService<IWeatherClient>()
            .GetCurrentAsync("Berlin", "top-secret", CancellationToken.None);

        Assert.True(result is ApiKeyRejected);
        Assert.Contains("top-secret", Assert.Single(handler.Addresses).Query, StringComparison.Ordinal);
        Assert.NotEmpty(logs.Messages);
        Assert.DoesNotContain(logs.Messages, message => message.Contains("top-secret", StringComparison.Ordinal));
    }

    // Previously failed chat requests were repeated up to three times, each with a complete new reply.
    [Fact]
    public async Task FailedChatRequests_AreNotRepeated()
    {
        using StubHttpMessageHandler handler =
            StubHttpMessageHandler.ReturningJson("{}", HttpStatusCode.ServiceUnavailable);
        IServiceCollection services = CreateServices();
        services.AddHttpClient(OllamaChatService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        await using ServiceProvider provider = services.BuildServiceProvider();

        List<ChatUpdate> updates =
            await provider.GetRequiredService<IChatService>().StreamReplyAsync([], null).ToListAsync();

        Assert.True(Assert.Single(updates) is ReplyFailed);
        Assert.Single(handler.Addresses);
    }

    private static ServiceCollection CreateServices(params (string Key, string Value)[] overrides)
    {
        AppPaths paths = AppPaths.Create(AppContext.BaseDirectory, AppContext.BaseDirectory);
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "shipped-appsettings.json"))
            .AddInMemoryCollection(overrides.Select(o => KeyValuePair.Create(o.Key, (string?)o.Value)))
            .Build();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddDeskDuckInfrastructure(configuration, paths);
        services.AddDeskDuckCore(configuration);

        // Provided by the desktop project.
        services.AddSingleton(Mock.Of<ISystemMetricsProvider>());
        services.AddSingleton(Mock.Of<IDuckWindowManager>());
        return services;
    }
}
