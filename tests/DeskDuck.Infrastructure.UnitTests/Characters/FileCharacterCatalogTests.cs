using DeskDuck.Core.Features.Characters;
using DeskDuck.Infrastructure.Characters;
using DeskDuck.Infrastructure.Configuration;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;

namespace DeskDuck.Infrastructure.UnitTests.Characters;

public sealed class FileCharacterCatalogTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly AppPaths _paths;
    private readonly FileCharacterCatalog _catalog;

    public FileCharacterCatalogTests()
    {
        _paths = AppPaths.Create(_directory.GetFile("app"), _directory.GetFile("data"));
        _paths.CreateDirectories();
        _catalog = new FileCharacterCatalog(_paths, new ListLogger<FileCharacterCatalog>());
        Add(_paths.IncludedCharactersDirectory, "cat", "idle.gif", "walk-left.gif", "walk-right.gif", "held.gif");
        Add(_paths.IncludedCharactersDirectory, "duck", "idle.gif");
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void IncludedCharacters_AreInTheirFixedOrderWithATranslatedName()
    {
        IReadOnlyList<Character> characters = _catalog.Load();

        Assert.Equal(["duck", "cat"], characters.Select(character => character.Id));
        Assert.Equal(["Ente", "Katze"], characters.Select(character => character.Name));
        Assert.Equal(
            ["idle.gif", "walk-left.gif", "walk-right.gif", "held.gif"], GetPictures(characters[1]));
    }

    // For the first try, a single picture is enough.
    [Fact]
    public void MissingPictures_AreReplacedByTheIdlePicture()
    {
        Add(_paths.CustomCharactersDirectory, "Eule", "idle.png", "walk-left.gif");

        Character owl = _catalog.Load()[^1];

        Assert.Equal(("custom:Eule", "Eule"), (owl.Id, owl.Name));
        Assert.Equal(["idle.png", "walk-left.gif", "idle.png", "idle.png"], GetPictures(owl));
    }

    [Fact]
    public void OwnCharacter_CanHaveTheNameOfAnIncludedOne()
    {
        Add(_paths.CustomCharactersDirectory, "cat", "idle.gif");

        Assert.Equal(["duck", "cat", "custom:cat"], _catalog.Load().Select(character => character.Id));
    }

    [Fact]
    public void FoldersWithoutAnIdlePicture_AreLeftOut()
    {
        Add(_paths.CustomCharactersDirectory, "incomplete", "walk-left.gif", "idle.txt");

        Assert.Equal(2, _catalog.Load().Count);
    }

    // Folder names can contain spaces, umlauts or "#", which have a special meaning in addresses.
    [Fact]
    public void UnusualFolderNames_LeadToTheRightFile()
    {
        Add(_paths.CustomCharactersDirectory, "Große Eule #1 100%", "idle.gif");

        Uri picture = _catalog.Load()[^1].IdleImage;

        Assert.True(picture.IsFile);
        Assert.True(File.Exists(picture.LocalPath), picture.LocalPath);
    }

    [Fact]
    public void WithoutTheFolderForOwnCharacters_TheIncludedOnesAreAvailable()
    {
        Directory.Delete(_paths.CustomCharactersDirectory);

        Assert.Equal(2, _catalog.Load().Count);
        Assert.Equal(_paths.CustomCharactersDirectory, _catalog.CustomFolder);
    }

    // This only happens with a damaged installation. The app then explains it at startup.
    [Fact]
    public void WithoutAnyCharacter_TheMissingFolderIsNamed()
    {
        Directory.Delete(_paths.IncludedCharactersDirectory, recursive: true);

        InvalidDataException error = Assert.Throws<InvalidDataException>(_catalog.Load);

        Assert.Contains(_paths.IncludedCharactersDirectory, error.Message, StringComparison.Ordinal);
    }

    private static string[] GetPictures(Character character) =>
    [
        .. new[] { character.IdleImage, character.WalkLeftImage, character.WalkRightImage, character.HeldImage }
            .Select(picture => Path.GetFileName(picture.LocalPath)),
    ];

    private static void Add(string folder, string name, params string[] files)
    {
        Directory.CreateDirectory(Path.Combine(folder, name));
        foreach (string file in files)
            File.WriteAllText(Path.Combine(folder, name, file), "");
    }
}
