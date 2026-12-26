using System.Net;
using System.Reflection;
using DeskDuck.Core.DependencyInjection;
using DeskDuck.Core.Features.Characters;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Reminders;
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

        Assert.Equal(7, provider.GetServices<IHostedService>().Count());
        Assert.NotNull(provider.GetRequiredService<CharacterViewModel>());
        Assert.NotNull(provider.GetRequiredService<SpeechBubbleViewModel>());
        Assert.NotNull(provider.GetRequiredService<AppMenu>());
        Assert.NotNull(provider.GetRequiredService<IDuckMovementController>());
        Assert.NotNull(provider.GetRequiredService<ISettingsRepository>());
        Assert.NotNull(provider.GetRequiredService<IChatService>());
        Assert.Equal(3, provider.GetServices<IChatTool>().Count());
    }

    // The timers and the state must be the same for the services and for the windows.
    [Fact]
    public async Task ServicesThatRunInTheBackground_AreTheOnesTheWindowsUse()
    {
        await using ServiceProvider provider = CreateServices().BuildServiceProvider();
        object[] hosted = [.. provider.GetServices<IHostedService>()];

        Assert.Contains((object)provider.GetRequiredService<IReminders>(), hosted);
        Assert.Contains((object)provider.GetRequiredService<IDoNotDisturb>(), hosted);
    }

    // The command line only needs the connection to RabbitMQ.
    [Fact]
    public async Task Publisher_WorksWithoutTheRestOfTheApp()
    {
        ServiceCollection services = new();
        services.AddLogging().AddDeskDuckPublisher(CreateConfiguration(("RabbitMQ:Port", "0")));
        await using ServiceProvider invalid = services.BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(invalid.GetRequiredService<INotificationPublisher>);

        services = new ServiceCollection();
        services.AddLogging().AddDeskDuckPublisher(CreateConfiguration());
        await using ServiceProvider provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<INotificationPublisher>());
    }

    public static TheoryData<Type, string> Options() => new()
    {
        { typeof(GeneralOptions), GeneralOptions.SectionName },
        { typeof(DuckOptions), DuckOptions.SectionName },
        { typeof(NotificationOptions), NotificationOptions.SectionName },
        { typeof(DoNotDisturbOptions), DoNotDisturbOptions.SectionName },
        { typeof(FocusOptions), FocusOptions.SectionName },
        { typeof(HotkeyOptions), HotkeyOptions.SectionName },
        { typeof(ChatOptions), ChatOptions.SectionName },
        { typeof(SystemMonitorOptions), SystemMonitorOptions.SectionName },
        { typeof(WeatherOptions), WeatherOptions.SectionName },
        { typeof(BrokerOptions), BrokerOptions.SectionName },
        { typeof(OllamaOptions), OllamaOptions.SectionName },
    };

    // A file that was edited by hand can contain null. The app has to explain that or accept it,
    // but it must not crash with a NullReferenceException.
    [Theory]
    [MemberData(nameof(Options))]
    public async Task NullInTheSettings_IsExplainedOrAccepted(Type type, string section)
    {
        foreach (PropertyInfo property in type.GetProperties().Where(property => property.CanWrite))
        {
            await using ServiceProvider provider =
                CreateServices(($"{section}:{property.Name}", null)).BuildServiceProvider();
            object options = provider.GetRequiredService(typeof(IOptions<>).MakeGenericType(type));

            Exception? error = Record.Exception(() =>
            {
                object value = options.GetType().GetProperty("Value")!.GetValue(options)!;
                _ = value.GetHashCode();
                _ = value.ToString();
            });

            Assert.True(
                error is null || error.InnerException is OptionsValidationException,
                $"{section}:{property.Name} causes {error}");
        }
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
    [InlineData("Notifications:DisplaySeconds", "1")]
    [InlineData("Notifications:Rules:0:DisplaySeconds", "9999")]
    [InlineData("Hotkeys:Menu", "M")]
    [InlineData("Focus:FocusMinutes", "0")]
    [InlineData("DoNotDisturb:ScheduleStart", "25:00")]
    public async Task InvalidSettings_AreFoundAtStartup(string key, string value)
    {
        await using ServiceProvider provider = CreateServices((key, value)).BuildServiceProvider();

        Exception? error = await Record.ExceptionAsync(() => provider
            .GetRequiredService<IAsyncStartupValidator>()
            .ValidateAsync(CancellationToken.None));

        // The second one is for texts that cannot even be converted, for example "25:00".
        Assert.True(error is OptionsValidationException or InvalidOperationException, $"{error}");
    }

    // Without a password, only RabbitMQ is missing. Previously the app did not start at all.
    [Fact]
    public async Task MissingPassword_DoesNotPreventTheStart()
    {
        await using ServiceProvider provider = CreateServices(("RabbitMQ:Password", "")).BuildServiceProvider();

        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);

        Assert.Empty(provider.GetRequiredService<IOptions<BrokerOptions>>().Value.Password);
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

    private static IConfiguration CreateConfiguration(params (string Key, string? Value)[] overrides) =>
        new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "shipped-appsettings.json"))
            .AddInMemoryCollection(overrides.Select(o => KeyValuePair.Create(o.Key, o.Value)))
            .Build();

    private static ServiceCollection CreateServices(params (string Key, string? Value)[] overrides)
    {
        // A folder that does not exist, so nothing is read from an earlier run.
        AppPaths paths = AppPaths.Create(
            AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "no-data"));
        IConfiguration configuration = CreateConfiguration(overrides);

        ServiceCollection services = new();
        services.AddLogging();
        services.AddDeskDuckInfrastructure(configuration, paths);
        services.AddDeskDuckCore(configuration);

        // Provided by the platform and the desktop project.
        services.AddSingleton(Mock.Of<ISystemMetricsProvider>());
        services.AddSingleton(Mock.Of<IFullScreenDetector>());
        services.AddSingleton(Mock.Of<IAutostart>());
        services.AddSingleton(Mock.Of<IAppShell>());
        return services;
    }
}
