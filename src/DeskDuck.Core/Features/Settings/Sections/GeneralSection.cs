using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Settings.Sections;

/// <summary>Language, automatic start, coordinates and the chat.</summary>
public sealed partial class GeneralSection : SettingsSection
{
    /// <summary>Gets the language choices. The first one is the language of Windows.</summary>
    public IReadOnlyList<string> Languages { get; } =
    [
        Strings.WindowsLanguage,
        .. AppLanguage.Available.Select(name => GetNativeName(CultureInfo.GetCultureInfo(name))),
    ];

    /// <summary>Gets or sets the index of the selected language.</summary>
    [ObservableProperty]
    public partial int LanguageIndex { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the app starts together with Windows. Windows
    /// stores this, so it is not part of the settings file.
    /// </summary>
    [ObservableProperty]
    public partial bool StartsWithWindows { get; set; }

    /// <summary>Gets or sets a value indicating whether the position is shown.</summary>
    [ObservableProperty]
    public partial bool ShowCoordinates { get; set; }

    /// <summary>Gets or sets a value indicating whether conversations are kept.</summary>
    [ObservableProperty]
    public partial bool SaveConversations { get; set; }

    /// <summary>Gets or sets a value indicating whether the chat may read system values.</summary>
    [ObservableProperty]
    public partial bool UseChatTools { get; set; }

    /// <inheritdoc/>
    internal override void Load(UserSettings settings)
    {
        // An empty text is the language of Windows. Anything else is shown as the language the app
        // really uses. Previously "de-DE" was shown as the language of Windows, and saving any
        // other setting switched the app to it.
        string language = settings.General.Language;
        LanguageIndex = string.IsNullOrWhiteSpace(language)
            ? 0
            : AppLanguage.Available.ToList().IndexOf(
                AppLanguage.Resolve(language, CultureInfo.InvariantCulture).Name) + 1;
        ShowCoordinates = settings.General.ShowCoordinates;
        SaveConversations = settings.Chat.SaveConversations;
        UseChatTools = settings.Chat.UseTools;
    }

    /// <inheritdoc/>
    internal override UserSettings Apply(UserSettings settings) => settings with
    {
        General = settings.General with
        {
            Language = LanguageIndex <= 0 ? string.Empty : AppLanguage.Available[LanguageIndex - 1],
            ShowCoordinates = ShowCoordinates,
        },
        Chat = new ChatOptions { SaveConversations = SaveConversations, UseTools = UseChatTools },
    };

    private static string GetNativeName(CultureInfo culture) =>
        culture.TextInfo.ToTitleCase(culture.NativeName);
}
