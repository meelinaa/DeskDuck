using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Features.Characters;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Settings.Sections;

/// <summary>The character and its movement.</summary>
/// <param name="catalog">Finds the available characters.</param>
public sealed partial class CharacterSection(ICharacterCatalog catalog) : SettingsSection
{
    /// <summary>Gets the available characters.</summary>
    public ObservableCollection<Character> Characters { get; } = [];

    /// <summary>Gets the folder for characters of the user.</summary>
    public string CustomFolder => catalog.CustomFolder;

    /// <summary>Gets or sets the selected character.</summary>
    [ObservableProperty]
    public partial Character? Selected { get; set; }

    /// <summary>Gets or sets the walking speed.</summary>
    [ObservableProperty]
    public partial double Speed { get; set; }

    /// <summary>Gets or sets the shortest wait in seconds.</summary>
    [ObservableProperty]
    public partial double MinWait { get; set; }

    /// <summary>Gets or sets the longest wait in seconds.</summary>
    [ObservableProperty]
    public partial double MaxWait { get; set; }

    /// <summary>Looks for new characters, for example after the user has added one.</summary>
    public void Refresh() => Show(Selected?.Id ?? Character.DefaultId);

    /// <inheritdoc/>
    internal override void Load(UserSettings settings)
    {
        Show(settings.General.Character);
        Speed = settings.Duck.Speed;
        MinWait = settings.Duck.MinWaitSeconds;
        MaxWait = settings.Duck.MaxWaitSeconds;
    }

    /// <inheritdoc/>
    internal override UserSettings Apply(UserSettings settings)
    {
        DuckOptions duck = settings.Duck;
        return settings with
        {
            General = settings.General with { Character = Selected?.Id ?? settings.General.Character },
            Duck = duck with
            {
                Speed = double.IsNaN(Speed)
                    ? duck.Speed
                    : Math.Clamp(Speed, DuckOptions.MinSpeed, DuckOptions.MaxSpeed),
                MinWaitSeconds = ToWholeNumber(MinWait, 0, DuckOptions.MaxWaitLimitSeconds, duck.MinWaitSeconds),
                MaxWaitSeconds = ToWholeNumber(MaxWait, 0, DuckOptions.MaxWaitLimitSeconds, duck.MaxWaitSeconds),
            },
        };
    }

    /// <inheritdoc/>
    internal override string? GetError() => MinWait > MaxWait ? Strings.ErrorWaitingTimes : null;

    private void Show(string id)
    {
        Characters.Clear();
        foreach (Character character in catalog.Load())
            Characters.Add(character);

        Selected = Characters.FirstOrDefault(character => character.Id == id) ?? Characters[0];
    }
}
