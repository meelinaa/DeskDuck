using System.Globalization;

namespace DeskDuck.Core.Localization;

/// <summary>
/// The language of the user interface. It does not use the culture of the current thread, because
/// background services would keep the old language after a change.
/// </summary>
public static class AppLanguage
{
    private const string Fallback = "en";

    // Static fields are initialized from top to bottom, and the last one needs the others.
    private static readonly string[] AvailableNames = ["de", "en", "fr", "es", "zh-Hans"];
    private static readonly CultureInfo WindowsLanguage = CultureInfo.CurrentUICulture;
    private static volatile CultureInfo _current = Resolve(null, WindowsLanguage);

    /// <summary>Raised when the language has changed.</summary>
    public static event Action? Changed;

    /// <summary>Gets the available languages.</summary>
    public static IReadOnlyList<string> Available => AvailableNames;

    /// <summary>Gets the current language. It also decides how numbers and times are written.</summary>
    public static CultureInfo Current => _current;

    /// <summary>Changes the language.</summary>
    /// <param name="language">The language, or an empty text for the language of Windows.</param>
    public static void Apply(string? language)
    {
        CultureInfo culture = Resolve(language, WindowsLanguage);
        if (culture.Equals(_current))
            return;

        _current = culture;
        Changed?.Invoke();
    }

    /// <summary>
    /// Finds the best available language. English is used for languages that are not available.
    /// </summary>
    /// <param name="language">The language, or an empty text for the language of Windows.</param>
    /// <param name="windows">The language of Windows.</param>
    internal static CultureInfo Resolve(string? language, CultureInfo windows)
    {
        CultureInfo wanted = windows;
        if (!string.IsNullOrWhiteSpace(language))
        {
            try
            {
                wanted = CultureInfo.GetCultureInfo(language);
            }
            catch (CultureNotFoundException)
            {
                wanted = CultureInfo.GetCultureInfo(Fallback);
            }
        }

        // Chinese is only available in simplified characters, which is better than English.
        if (wanted.TwoLetterISOLanguageName == "zh")
            return CultureInfo.GetCultureInfo("zh-Hans");

        return CultureInfo.GetCultureInfo(
            AvailableNames.FirstOrDefault(name => name == wanted.TwoLetterISOLanguageName) ?? Fallback);
    }
}
