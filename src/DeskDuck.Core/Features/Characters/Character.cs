using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Characters;

/// <summary>An animal that can walk across the desktop.</summary>
/// <param name="Id">The fixed name that is stored in the settings.</param>
/// <param name="Name">The name shown to the user.</param>
/// <param name="IdleImage">The address of the picture for sitting.</param>
/// <param name="WalkLeftImage">The address of the picture for walking to the left.</param>
/// <param name="WalkRightImage">The address of the picture for walking to the right.</param>
/// <param name="HeldImage">The address of the picture while it is held with the mouse.</param>
public sealed record Character(
    string Id,
    string Name,
    Uri IdleImage,
    Uri WalkLeftImage,
    Uri WalkRightImage,
    Uri HeldImage)
{
    /// <summary>The character that is used when the selected one does not exist.</summary>
    public const string DefaultId = "duck";

    /// <summary>The included characters, in the order in which they are shown.</summary>
    public static readonly IReadOnlyList<string> IncludedIds =
        [DefaultId, "pixel-duck", "cat", "dog", "rabbit", "penguin", "frog"];

    /// <summary>Returns the name of an included character in the current language.</summary>
    /// <param name="id">The character.</param>
    public static string GetIncludedName(string id) => id switch
    {
        DefaultId => Strings.CharacterDuck,
        "pixel-duck" => Strings.CharacterPixelDuck,
        "cat" => Strings.CharacterCat,
        "dog" => Strings.CharacterDog,
        "rabbit" => Strings.CharacterRabbit,
        "penguin" => Strings.CharacterPenguin,
        "frog" => Strings.CharacterFrog,
        _ => id,
    };

    /// <summary>Returns the picture for a state.</summary>
    /// <param name="state">What the character is doing.</param>
    public Uri GetImage(DuckState state) => state switch
    {
        DuckState.WalkingLeft => WalkLeftImage,
        DuckState.WalkingRight => WalkRightImage,
        DuckState.Held => HeldImage,
        _ => IdleImage,
    };
}

/// <summary>Finds the available characters.</summary>
public interface ICharacterCatalog
{
    /// <summary>Gets the folder in which users can add their own characters.</summary>
    string CustomFolder { get; }

    /// <summary>
    /// Returns all characters: first the included ones, then those of the user. Incomplete ones
    /// are left out. There is always at least one.
    /// </summary>
    IReadOnlyList<Character> Load();
}
