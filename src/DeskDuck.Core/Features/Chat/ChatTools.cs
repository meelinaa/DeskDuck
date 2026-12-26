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

    // Whole words only. Previously "pancake batter" was a question about the battery.
    [GeneratedRegex(
        @"\b(akku\w*|batter(y|ies|ie\w*)|bater[ií]as?)\b|电量|电池",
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

    // Whole words only, otherwise "ram" would also match "ramen". "Slow" only counts together with
    // the computer. Previously "explain it slowly" and "recette de lentilles" offered this tool.
    [GeneratedRegex(
        @"\b(cpu|ram|pc|prozessor\w*|processors?|processeurs?|procesador(es)?|auslastung|arbeitsspeicher"
        + @"|memory|m[eé]moire|memoria|system load|charge du syst[eè]me|carga del sistema)\b"
        + @"|\b(computer|rechner|laptop|ordinateur|ordenador)\b.*\b(langsam|slow|lent|lento)\b"
        + @"|\b(langsam|slow|lent|lento)\b.*\b(computer|rechner|laptop|ordinateur|ordenador)\b"
        + @"|处理器|内存|负载|卡顿|很慢",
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
    /// <remarks>
    /// Not offered while the weather is turned off. Previously the chat still sent requests with
    /// the stored key.
    /// </remarks>
    public bool IsRelevant(string question) => options.Value.Enabled && Topic().IsMatch(question);

    /// <inheritdoc/>
    public async Task<string> RunAsync(
        IReadOnlyDictionary<string, string> arguments,
        CancellationToken cancellationToken)
    {
        WeatherOptions current = options.Value;
        if (!current.Enabled)
            return "The weather is not available, because the user turned it off in the settings.";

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

    // Whole words only. Previously "rainbow", "Regenbogen", "regenerate" and "Snowden" were
    // questions about the weather. "Tiempo" also means time, so it only counts in phrases.
    [GeneratedRegex(
        @"\b(wetter\w*|weather|m[eé]t[eé]o|clima|temp[eé]ratur(e|a|en)?|regen(schirm\w*|wetter|jacke)?|regn(et|en)"
        + @"|rain(s|ing|y)?|pluie|parapluie|lluvia|llueve|paraguas|umbrella|schnee|schneit|snow(s|ing|y)?|neige"
        + @"|nieve|nieva|sonnig|sunny|qu[eé] tiempo|(buen|mal) tiempo|tiempo (hace|har[aá]))\b"
        + @"|天气|气温|温度|下雨|下雪|雨伞",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Topic();
}
