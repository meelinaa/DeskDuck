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
    // The stored waits. An emptied box keeps them, so the check has to compare with them.
    private DuckOptions _stored = new();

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
        _stored = settings.Duck;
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
                MinWaitSeconds = GetWait(MinWait, duck.MinWaitSeconds),
                MaxWaitSeconds = GetWait(MaxWait, duck.MaxWaitSeconds),
            },
        };
    }

    /// <inheritdoc/>
    internal override string? GetError() =>
        GetWait(MinWait, _stored.MinWaitSeconds) > GetWait(MaxWait, _stored.MaxWaitSeconds)
            ? Strings.ErrorWaitingTimes
            : null;

    // The value that is saved. An empty box reports NaN, and every comparison with NaN is false,
    // so comparing the boxes directly let 5 to 2 seconds through when one of them was empty.
    private static int GetWait(double value, int stored) =>
        ToWholeNumber(value, 0, DuckOptions.MaxWaitLimitSeconds, stored);

    private void Show(string id)
    {
        Characters.Clear();
        foreach (Character character in catalog.Load())
            Characters.Add(character);

        Selected = Characters.FirstOrDefault(character => character.Id == id) ?? Characters[0];
    }
}
