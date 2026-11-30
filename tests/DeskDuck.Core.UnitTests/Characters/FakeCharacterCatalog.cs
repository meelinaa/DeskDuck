using DeskDuck.Core.Features.Characters;

namespace DeskDuck.Core.UnitTests.Characters;

/// <summary>A catalog without files. Each character has its ID as its name.</summary>
internal sealed class FakeCharacterCatalog(params string[] ids) : ICharacterCatalog
{
    public List<string> Ids { get; } = [.. ids];

    public string CustomFolder => "custom";

    public IReadOnlyList<Character> Load() => [.. Ids.Select(Create)];

    private static Character Create(string id)
    {
        Uri GetImage(string name) => new($"https://pictures/{id}/{name}.gif");
        return new Character(
            id, id, GetImage("idle"), GetImage("walk-left"), GetImage("walk-right"), GetImage("held"));
    }
}
