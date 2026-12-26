using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Features.Movement;

namespace DeskDuck.Core.Features.Characters;

/// <summary>View model of the character on the desktop: its picture and position.</summary>
/// <param name="catalog">Finds the available characters.</param>
public sealed partial class CharacterViewModel(ICharacterCatalog catalog) : ObservableObject
{
    private Character? _character;
    private DuckState _state = DuckState.Stopped;

    /// <summary>Gets or sets the address of the current picture.</summary>
    [ObservableProperty]
    public partial Uri? Image { get; set; }

    /// <summary>Gets or sets the name for screen readers.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the position as text.</summary>
    [ObservableProperty]
    public partial string CoordinatesText { get; set; } = "X: 0, Y: 0";

    /// <summary>Gets or sets a value indicating whether the position is shown.</summary>
    [ObservableProperty]
    public partial bool AreCoordinatesVisible { get; set; } = true;

    /// <summary>Shows another character. An unknown one is replaced by the first available one.</summary>
    /// <param name="id">The character.</param>
    public void Select(string id)
    {
        IReadOnlyList<Character> characters = catalog.Load();
        _character = characters.FirstOrDefault(character => character.Id == id) ?? characters[0];
        Name = _character.Name;
        Image = _character.GetImage(_state);
    }

    /// <summary>Shows the picture that matches the state.</summary>
    /// <param name="state">What the character is doing.</param>
    public void OnStateChanged(DuckState state)
    {
        _state = state;
        Image = _character?.GetImage(state);
    }

    /// <summary>Updates the position text.</summary>
    /// <param name="x">The x position.</param>
    /// <param name="y">The y position.</param>
    public void OnPositionChanged(int x, int y) => CoordinatesText = $"X: {x}, Y: {y}";
}
