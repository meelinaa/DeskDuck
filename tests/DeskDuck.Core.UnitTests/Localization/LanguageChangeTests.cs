using DeskDuck.Core.Localization;

namespace DeskDuck.Core.UnitTests.Localization;

/// <summary>
/// Changes the language of the whole process. These tests run alone after all others, because the
/// others check German texts.
/// </summary>
[CollectionDefinition(CollectionName, DisableParallelization = true)]
[Collection(CollectionName)]
public sealed class LanguageChangeTests : IDisposable
{
    private const string CollectionName = "Language change";

    private int _changes;

    public LanguageChangeTests() => AppLanguage.Changed += OnChanged;

    public void Dispose()
    {
        AppLanguage.Changed -= OnChanged;
        AppLanguage.Apply("de");
    }

    [Fact]
    public void NewLanguage_AppliesAtOnce()
    {
        Assert.Equal("Einstellungen", Strings.Settings);

        AppLanguage.Apply("fr");
        Assert.Equal("Paramètres", Strings.Settings);

        AppLanguage.Apply("zh-Hans");
        Assert.Equal("设置", Strings.Settings);
        Assert.Equal(2, _changes);
    }

    // Otherwise, every change of another setting would update all windows.
    [Fact]
    public void SameLanguage_IsNoChange()
    {
        AppLanguage.Apply("de");
        AppLanguage.Apply("de-AT");

        Assert.Equal(0, _changes);
    }

    // Background services run on other threads. They must not keep the old language.
    [Fact]
    public async Task NewLanguage_AppliesToAllThreads()
    {
        using SemaphoreSlim changed = new(0);
        Task<string> reading = Task.Run(async () =>
        {
            await changed.WaitAsync();
            return Strings.WeatherNow("Paris", 12.5, "pluie");
        });

        AppLanguage.Apply("en");
        changed.Release();

        Assert.Equal("Paris: 12.5 °C, pluie", await reading);
    }

    private void OnChanged() => _changes++;
}
