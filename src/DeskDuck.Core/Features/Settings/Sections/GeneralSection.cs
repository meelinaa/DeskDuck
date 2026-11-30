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
        // An empty text is the language of Windows. Unknown languages are treated the same way.
        int index = AppLanguage.Available.ToList().IndexOf(settings.General.Language);
        LanguageIndex = index + 1;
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
