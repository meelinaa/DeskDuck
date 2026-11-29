using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.SystemMonitor;
using DeskDuck.Core.Features.Weather;
using DeskDuck.TestSupport;
using Moq;

namespace DeskDuck.Core.UnitTests.Settings;

public sealed class SettingsViewModelTests
{
    private readonly Mock<ISettingsRepository> _repository = new();
    private UserSettings _stored = new()
    {
        General = new GeneralOptions { ShowCoordinates = false },
        Duck = new DuckOptions { Speed = 3.5, MinWaitSeconds = 2, MaxWaitSeconds = 8 },
        Publishers = new PublisherSettings
        {
            SystemMonitor = new SystemMonitorOptions
            {
                Enabled = false,
                CheckIntervalSeconds = 42,
                BatteryWarningEnabled = false,
                BatteryWarningThresholdPercent = 11,
                CpuWarningEnabled = false,
                CpuWarningThresholdPercent = 71,
                RamWarningEnabled = false,
                RamWarningThresholdPercent = 81,
            },
            Weather = new WeatherOptions
            {
                Enabled = false,
                IntervalMinutes = 45,
                ApiKey = "key",
                DefaultCity = "Bremen",
                OverrideCity = "Hamburg",
            },
        },
    };

    public SettingsViewModelTests()
    {
        _repository.Setup(r => r.Load()).Returns(() => _stored);
        _repository
            .Setup(r => r.Save(It.IsAny<UserSettings>()))
            .Callback<UserSettings>(settings => _stored = settings);
    }

    [Fact]
    public void NewViewModel_ShowsTheStoredSettings()
    {
        SettingsViewModel viewModel = Create();

        Assert.False(viewModel.ShowCoordinatesEnabled);
        Assert.Equal(3.5, viewModel.DuckSpeed);
        Assert.Equal(2, viewModel.DuckMinWait);
        Assert.Equal(8, viewModel.DuckMaxWait);
        Assert.False(viewModel.SysMonitorEnabled);
        Assert.Equal(42, viewModel.SysCheckInterval);
        Assert.False(viewModel.BatteryEnabled);
        Assert.Equal(11, viewModel.BatteryThreshold);
        Assert.False(viewModel.CpuEnabled);
        Assert.Equal(71, viewModel.CpuThreshold);
        Assert.False(viewModel.RamEnabled);
        Assert.Equal(81, viewModel.RamThreshold);
        Assert.False(viewModel.WeatherEnabled);
        Assert.Equal(45, viewModel.WeatherInterval);
        Assert.Equal("key", viewModel.WeatherApiKey);
        Assert.Equal("Hamburg", viewModel.WeatherOverrideCity);
        Assert.False(viewModel.HasError);
    }

    // Covers every field at once: loading and saving must not change anything.
    // Previously this reset the default city to "Berlin".
    [Fact]
    public void Save_WithoutEdits_ChangesNothing()
    {
        UserSettings before = _stored;

        Assert.True(Create().Save());

        Assert.Equal(before, _stored);
        _repository.Verify(r => r.Save(It.IsAny<UserSettings>()), Times.Once);
    }

    [Fact]
    public void Save_StoresTheEditedValues()
    {
        SettingsViewModel viewModel = Create();
        viewModel.ShowCoordinatesEnabled = true;
        viewModel.DuckSpeed = 7.5;
        viewModel.RamThreshold = 95;
        viewModel.WeatherEnabled = true;
        viewModel.WeatherApiKey = "  new key  ";
        viewModel.WeatherOverrideCity = " Köln ";

        Assert.True(viewModel.Save());

        Assert.True(_stored.General.ShowCoordinates);
        Assert.Equal(7.5, _stored.Duck.Speed);
        Assert.Equal(95, _stored.Publishers.SystemMonitor.RamWarningThresholdPercent);
        Assert.True(_stored.Publishers.Weather.Enabled);
        Assert.Equal("new key", _stored.Publishers.Weather.ApiKey);
        Assert.Equal("Köln", _stored.Publishers.Weather.OverrideCity);
    }

    // An emptied number box reports NaN. Previously that was stored as 0, so the weather was requested every minute.
    [Fact]
    public void Save_WithEmptyNumberBoxes_KeepsTheStoredValues()
    {
        UserSettings before = _stored;
        SettingsViewModel viewModel = Create();
        viewModel.DuckSpeed = double.NaN;
        viewModel.DuckMinWait = double.NaN;
        viewModel.DuckMaxWait = double.NaN;
        viewModel.SysCheckInterval = double.NaN;
        viewModel.WeatherInterval = double.NaN;

        Assert.True(viewModel.Save());

        Assert.Equal(before, _stored);
    }

    [Theory]
    [InlineData(-5, 1, 1, 0.1)]
    [InlineData(1e12, 3600, 1440, 50)]
    public void Save_LimitsValuesToTheAllowedRange(
        double input, int expectedSeconds, int expectedMinutes, double expectedSpeed)
    {
        SettingsViewModel viewModel = Create();
        viewModel.SysCheckInterval = input;
        viewModel.WeatherInterval = input;
        viewModel.DuckSpeed = input;

        Assert.True(viewModel.Save());

        Assert.Equal(expectedSeconds, _stored.Publishers.SystemMonitor.CheckIntervalSeconds);
        Assert.Equal(expectedMinutes, _stored.Publishers.Weather.IntervalMinutes);
        Assert.Equal(expectedSpeed, _stored.Duck.Speed);
    }

    [Fact]
    public void Save_WhenTheShortestWaitIsTooLong_ShowsAnErrorAndStoresNothing()
    {
        SettingsViewModel viewModel = Create();
        viewModel.DuckMinWait = 20;
        viewModel.DuckMaxWait = 10;

        Assert.False(viewModel.Save());

        Assert.True(viewModel.HasError);
        _repository.Verify(r => r.Save(It.IsAny<UserSettings>()), Times.Never);

        viewModel.DuckMaxWait = 30;
        Assert.True(viewModel.Save());
        Assert.False(viewModel.HasError);
    }

    // Previously default values were loaded after a read error, and saving them overwrote everything.
    [Fact]
    public void Save_WhenTheSettingsCannotBeRead_StoresNothing()
    {
        _repository.Setup(r => r.Load()).Throws(new SettingsException("Datei ist beschädigt"));
        SettingsViewModel viewModel = Create();
        Assert.Contains("beschädigt", viewModel.ErrorMessage, StringComparison.Ordinal);

        Assert.False(viewModel.Save());

        _repository.Verify(r => r.Save(It.IsAny<UserSettings>()), Times.Never);
    }

    // Previously write errors were only logged, and the window closed as if everything had been saved.
    [Fact]
    public void Save_WhenWritingFails_ShowsTheError()
    {
        _repository
            .Setup(r => r.Save(It.IsAny<UserSettings>()))
            .Throws(new SettingsException("Kein Speicherplatz"));
        SettingsViewModel viewModel = Create();

        Assert.False(viewModel.Save());

        Assert.Contains("Kein Speicherplatz", viewModel.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void ErrorMessage_WhenChanged_AlsoUpdatesHasError()
    {
        SettingsViewModel viewModel = Create();
        List<string?> changed = [];
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.ErrorMessage = "Fehler";

        Assert.Contains(nameof(SettingsViewModel.HasError), changed);
    }

    private SettingsViewModel Create() => new(_repository.Object, new ListLogger<SettingsViewModel>());
}
