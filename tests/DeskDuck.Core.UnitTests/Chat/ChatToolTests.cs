using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;
using DeskDuck.TestSupport;
using Moq;

namespace DeskDuck.Core.UnitTests.Chat;

public sealed class ChatToolTests
{
    private static readonly Dictionary<string, string> NoArguments = [];

    private readonly Mock<ISystemMetricsProvider> _metrics = new();
    private readonly Mock<IWeatherClient> _weather = new();

    [Theory]
    [InlineData(81.6, true, "The battery level is 82 %. It is charging.")]
    [InlineData(15, false, "The battery level is 15 %. It is not charging.")]
    public async Task BatteryTool_ReturnsTheLevel(double percent, bool isCharging, string expected)
    {
        _metrics.Setup(m => m.GetBattery()).Returns(new BatteryReading(percent, isCharging));

        Assert.Equal(expected, await RunAsync(new BatteryTool(_metrics.Object)));
    }

    [Fact]
    public async Task BatteryTool_WithoutABattery_SaysSo()
    {
        _metrics.Setup(m => m.GetBattery()).Returns((BatteryReading?)null);

        Assert.Equal("This computer has no battery.", await RunAsync(new BatteryTool(_metrics.Object)));
    }

    [Theory]
    [InlineData(12.4, 56.7, "CPU usage: 12 %. Memory usage: 57 %.")]
    [InlineData(null, null, "CPU usage: unknown. Memory usage: unknown.")]
    public async Task SystemLoadTool_ReturnsBothValues(double? cpu, double? memory, string expected)
    {
        _metrics.Setup(m => m.GetCpuUsageAsync(It.IsAny<CancellationToken>())).ReturnsAsync(cpu);
        _metrics.Setup(m => m.GetRamUsage()).Returns(memory);

        Assert.Equal(expected, await RunAsync(new SystemLoadTool(_metrics.Object)));
    }

    [Theory]
    [InlineData("Paris", "Paris")]
    [InlineData(" ", "Hamburg")]
    [InlineData(null, "Hamburg")]
    public async Task WeatherTool_UsesTheWantedCityOrTheOneOfTheUser(string? wanted, string expected)
    {
        _weather
            .Setup(w => w.GetCurrentAsync(expected, "key", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WeatherReport(-3.4, "Schnee"));

        string result = await RunAsync(CreateWeatherTool("key"), wanted);

        Assert.Equal($"Weather in {expected}: -3.4 °C, Schnee.", result);
    }

    [Fact]
    public async Task WeatherTool_WithoutAnApiKey_SendsNoRequest()
    {
        string result = await RunAsync(CreateWeatherTool(" "));

        Assert.Contains("no API key", result, StringComparison.Ordinal);
        _weather.VerifyNoOtherCalls();
    }

    // Previously the chat still sent requests with the stored key.
    [Fact]
    public async Task WeatherTool_WhenTheWeatherIsOff_IsNotOfferedAndSendsNoRequest()
    {
        WeatherTool tool = new(
            LiveOptionsFactory.Create(new WeatherOptions { Enabled = false, ApiKey = "key", OverrideCity = "Hamburg" }),
            _weather.Object);

        Assert.False(tool.IsRelevant("What's the weather like in London?"));
        Assert.Contains("turned it off", await RunAsync(tool), StringComparison.Ordinal);
        _weather.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task WeatherTool_ExplainsWrongSettings()
    {
        _weather
            .Setup(w => w.GetCurrentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CityNotFound("Atlantis"));

        Assert.Contains("Atlantis", await RunAsync(CreateWeatherTool("key"), "Atlantis"), StringComparison.Ordinal);
    }

    // One question in each language.
    [Theory]
    [InlineData("Wie voll ist mein Akku?", "battery")]
    [InlineData("What's my BATTERY level?", "battery")]
    [InlineData("Quel est le niveau de la batterie ?", "battery")]
    [InlineData("¿Cuánta batería me queda?", "battery")]
    [InlineData("还剩多少电量？", "battery")]
    [InlineData("Wie hoch ist die Auslastung?", "load")]
    [InlineData("Is my RAM full?", "load")]
    [InlineData("Pourquoi mon PC est-il si lent ?", "load")]
    [InlineData("¿Cómo está el procesador?", "load")]
    [InlineData("我的内存满了吗？", "load")]
    [InlineData("Brauche ich heute einen Regenschirm?", "weather")]
    [InlineData("What's the weather like in London?", "weather")]
    [InlineData("Quel temps ? Donne-moi la météo.", "weather")]
    [InlineData("¿Llueve en Madrid?", "weather")]
    [InlineData("今天天气怎么样？", "weather")]
    [InlineData("Wie sind Akku und Wetter?", "battery weather")]
    [InlineData("Was ist die Hauptstadt von Frankreich?", "")]
    [InlineData("Schreibe mir ein Programm für ein Drama über Ramen.", "")]
    [InlineData("Tell me a joke about ducks.", "")]
    [InlineData("Raconte-moi une histoire.", "")]
    [InlineData("¿Quién escribió Don Quijote?", "")]
    [InlineData("你好！", "")]
    // Previously these offered a tool, and small models use every tool they get.
    [InlineData("How do I make pancake batter?", "")]
    [InlineData("Explain it slowly, please.", "")]
    [InlineData("Why is this song so slow?", "")]
    [InlineData("Une recette de lentilles ?", "")]
    [InlineData("Draw a rainbow.", "")]
    [InlineData("Was bedeutet ein Regenbogen?", "")]
    [InlineData("How do I regenerate my SSH key?", "")]
    [InlineData("Who is Edward Snowden?", "")]
    [InlineData("¿Cuánto tiempo tarda un huevo?", "")]
    // Other word forms still count.
    [InlineData("Wie ist der Batteriestand?", "battery")]
    [InlineData("My laptop is so slow today.", "load")]
    [InlineData("Is it raining in Berlin?", "weather")]
    [InlineData("Will it snow tomorrow?", "weather")]
    [InlineData("Regnet es morgen?", "weather")]
    [InlineData("¿Qué tiempo hace en Madrid?", "weather")]
    public void Tools_AreOnlyOfferedForFittingQuestions(string question, string expected)
    {
        Dictionary<string, IChatTool> tools = new()
        {
            ["battery"] = new BatteryTool(_metrics.Object),
            ["load"] = new SystemLoadTool(_metrics.Object),
            ["weather"] = CreateWeatherTool("key"),
        };

        Assert.Equal(
            expected,
            string.Join(' ', tools.Where(tool => tool.Value.IsRelevant(question)).Select(tool => tool.Key)));
    }

    [Fact]
    public void Tools_HaveDifferentNamesAndADescription()
    {
        IChatTool[] tools =
            [new BatteryTool(_metrics.Object), new SystemLoadTool(_metrics.Object), CreateWeatherTool("key")];

        Assert.Equal(tools.Length, tools.Select(tool => tool.Name).Distinct().Count());
        Assert.Equal(tools.Length, tools.Select(tool => tool.DisplayName).Distinct().Count());
        Assert.All(tools, tool => Assert.NotEmpty(tool.Description));
        Assert.Equal(["city"], tools.SelectMany(tool => tool.Parameters).Select(parameter => parameter.Name));
    }

    private static Task<string> RunAsync(IChatTool tool, string? city = null) => tool.RunAsync(
        city is null ? NoArguments : new Dictionary<string, string> { ["city"] = city },
        CancellationToken.None);

    private WeatherTool CreateWeatherTool(string apiKey) => new(
        LiveOptionsFactory.Create(new WeatherOptions { ApiKey = apiKey, OverrideCity = "Hamburg" }),
        _weather.Object);
}
