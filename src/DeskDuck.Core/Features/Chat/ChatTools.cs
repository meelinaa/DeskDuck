using System.Globalization;
using System.Text.RegularExpressions;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Chat;

/// <summary>Lets the model read the battery level.</summary>
/// <param name="metrics">Reads the system state.</param>
internal sealed partial class BatteryTool(ISystemMetricsProvider metrics) : IChatTool
{
    /// <inheritdoc/>
    public string Name => "get_battery";

    /// <inheritdoc/>
    public string Description => "Returns the battery level of the user's computer in percent.";

    /// <inheritdoc/>
    public IReadOnlyList<ChatToolParameter> Parameters => [];

    /// <inheritdoc/>
    public string DisplayName => Strings.ToolBattery;

    /// <inheritdoc/>
    public bool IsRelevant(string question) => Topic().IsMatch(question);

    /// <inheritdoc/>
    public Task<string> RunAsync(
        IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken) => Task.FromResult(Describe(metrics.GetBattery()));

    private static string Describe(BatteryReading? reading)
    {
        if (reading is not { } battery)
            return "This computer has no battery.";

        string status = battery.IsCharging ? "charging" : "not charging";
        return string.Create(
            CultureInfo.InvariantCulture, $"The battery level is {battery.Percent:F0} %. It is {status}.");
    }

    [GeneratedRegex(
        @"\b(akku|batter|bater[ií]a)|电量|电池",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Topic();
}

/// <summary>Lets the model read the processor and memory load.</summary>
/// <param name="metrics">Reads the system state.</param>
internal sealed partial class SystemLoadTool(ISystemMetricsProvider metrics) : IChatTool
{
    /// <inheritdoc/>
    public string Name => "get_system_load";

    /// <inheritdoc/>
    public string Description =>
        "Returns the current processor (CPU) and memory (RAM) usage of the user's computer in percent.";

    /// <inheritdoc/>
    public IReadOnlyList<ChatToolParameter> Parameters => [];

    /// <inheritdoc/>
    public string DisplayName => Strings.ToolSystemLoad;

    /// <inheritdoc/>
    public bool IsRelevant(string question) => Topic().IsMatch(question);

    /// <inheritdoc/>
    public async Task<string> RunAsync(
        IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken)
    {
        double? cpu = await metrics.GetCpuUsageAsync(cancellationToken);
        return $"CPU usage: {Format(cpu)}. Memory usage: {Format(metrics.GetRamUsage())}.";
    }

    private static string Format(double? value) => value is { } percent
        ? string.Create(CultureInfo.InvariantCulture, $"{percent:F0} %")
        : "unknown";

    // Short words need an end. Otherwise, "ram" would also match "ramen".
    [GeneratedRegex(
        @"\b(cpu|ram|pc)\b|\b(prozessor|processor|processeur|procesador|auslastung|arbeitsspeicher"
        + @"|memory|m[eé]moire|memoria|system load|charge du|carga del|langsam|slow|lent)|处理器|内存|负载|卡顿|很慢",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Topic();
}

/// <summary>Lets the model request the current weather.</summary>
/// <param name="options">The API key and the city of the user.</param>
/// <param name="client">Requests the weather.</param>
internal sealed partial class WeatherTool(LiveOptions<WeatherOptions> options, IWeatherClient client) : IChatTool
{
    private const string City = "city";

    /// <inheritdoc/>
    public string Name => "get_weather";

    /// <inheritdoc/>
    public string Description => "Returns the current weather for a city.";

    /// <inheritdoc/>
    public IReadOnlyList<ChatToolParameter> Parameters =>
        [new(City, "The name of the city. Leave it out to use the city of the user.")];

    /// <inheritdoc/>
    public string DisplayName => Strings.Weather;

    /// <inheritdoc/>
    public bool IsRelevant(string question) => Topic().IsMatch(question);

    /// <inheritdoc/>
    public async Task<string> RunAsync(
        IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken)
    {
        WeatherOptions current = options.Value;
        if (string.IsNullOrWhiteSpace(current.ApiKey))
            return "The weather is not available, because no API key is set up in the settings.";

        string city = arguments.TryGetValue(City, out string? wanted) && !string.IsNullOrWhiteSpace(wanted)
            ? wanted
            : current.GetCity();

        return await client.GetCurrentAsync(city, current.ApiKey, cancellationToken) switch
        {
            WeatherReport report => string.Create(
                CultureInfo.InvariantCulture,
                $"Weather in {city}: {report.TemperatureCelsius:F1} °C, {report.Description}."),
            WeatherSetupProblem problem => $"The weather is not available: {WeatherService.Explain(problem)}",
        };
    }

    [GeneratedRegex(
        @"\b(wetter|weather|m[eé]t[eé]o|clima|tiempo|temp[eé]ratur|regen|rain|pluie|parapluie|lluvia|llueve|paraguas"
        + @"|umbrella|schnee|snow|neige|nieve|sonnig|sunny)|天气|气温|温度|下雨|下雪|雨伞",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Topic();
}
