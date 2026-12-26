using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.UnitTests.Localization;

/// <summary>
/// Checks the texts of all languages. These tests do not change the language of the app, because
/// other tests run at the same time.
/// </summary>
public sealed partial class LocalizationTests
{
    private static readonly ResourceManager Resources =
        new("DeskDuck.Core.Localization.Strings", typeof(Strings).Assembly);

    public static TheoryData<string> Languages() => [.. AppLanguage.Available];

    [Theory]
    [InlineData("de", "fr-FR", "de")]
    [InlineData("zh-Hans", "de-DE", "zh-Hans")]
    // An empty text is the language of Windows.
    [InlineData("", "de-AT", "de")]
    [InlineData(null, "es-MX", "es")]
    [InlineData("", "fr-CA", "fr")]
    [InlineData("", "zh-CN", "zh-Hans")]
    [InlineData("", "zh-TW", "zh-Hans")]
    // Everything else is shown in English.
    [InlineData("", "it-IT", "en")]
    [InlineData("it", "de-DE", "en")]
    [InlineData("not a language", "de-DE", "en")]
    public void Language_IsTheBestAvailableOne(string? setting, string windows, string expected) =>
        Assert.Equal(expected, AppLanguage.Resolve(setting, CultureInfo.GetCultureInfo(windows)).Name);

    // Without this, a missing text would silently be shown in English.
    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryLanguage_HasAllTexts(string language)
    {
        string[] expected = [.. GetProperties().Select(member => member.Name).Order(StringComparer.Ordinal)];

        Dictionary<string, string> texts = Load(language);

        Assert.Equal(expected, texts.Keys.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(texts, text => string.IsNullOrWhiteSpace(text.Value));
    }

    // "Hello {0}" with a missing or additional placeholder would lose a value or fail at runtime.
    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryLanguage_UsesTheSameValues(string language)
    {
        Dictionary<string, string> english = Load("en");

        foreach ((string name, string text) in Load(language))
            Assert.Equal((name, GetPlaceholders(english[name])), (name, GetPlaceholders(text)));
    }

    [Fact]
    public void EveryTextWithoutValues_CanBeRead()
    {
        Dictionary<string, string> german = Load("de");

        foreach (PropertyInfo property in GetProperties().OfType<PropertyInfo>())
            Assert.Equal((property.Name, german[property.Name]), (property.Name, property.GetValue(null)));
    }

    [Fact]
    public void EveryTextWithValues_CanBeCreated()
    {
        foreach (MethodInfo method in GetProperties().OfType<MethodInfo>())
        {
            object[] values = [.. method.GetParameters().Select(parameter => CreateValue(parameter.ParameterType))];

            string text = Assert.IsType<string>(method.Invoke(null, values));

            Assert.Equal(values.Length, GetPlaceholders(Load("en")[method.Name]).Length);
            Assert.DoesNotContain('{', text);
        }
    }

    [Fact]
    public void Texts_AreReallyTranslated()
    {
        string[] languages = [.. AppLanguage.Available];

        Assert.Equal(languages.Length, languages.Select(language => Load(language)["Settings"]).Distinct().Count());
        Assert.Equal("Einstellungen", Strings.Settings);
    }

    private static IEnumerable<MemberInfo> GetProperties() => typeof(Strings)
        .GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
        .Where(member => member is PropertyInfo or MethodInfo { IsSpecialName: false });

    private static Dictionary<string, string> Load(string language)
    {
        // The English texts are the neutral ones.
        CultureInfo culture = language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
        ResourceSet? texts = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false);

        Assert.NotNull(texts);
        return texts.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
    }

    private static string GetPlaceholders(string text) => string.Concat(
        Placeholder().Matches(text).Select(match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));

    private static object CreateValue(Type type)
    {
        if (type == typeof(string))
            return "text";

        return type == typeof(DateTimeOffset)
            ? new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero)
            : Convert.ChangeType(7, type, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"\{(\d)(?::[^}]*)?\}")]
    private static partial Regex Placeholder();
}
