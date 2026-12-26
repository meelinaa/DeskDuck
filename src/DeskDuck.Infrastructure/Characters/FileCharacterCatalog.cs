using DeskDuck.Core.Features.Characters;
using DeskDuck.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Infrastructure.Characters;

/// <summary>
/// Finds characters in folders. Each character is a folder with pictures. Only "idle" is
/// required. It replaces all pictures that are missing.
/// </summary>
internal sealed partial class FileCharacterCatalog(
    AppPaths paths,
    ILogger<FileCharacterCatalog> logger) : ICharacterCatalog
{
    private static readonly string[] Extensions = [".gif", ".png"];

    private readonly ILogger _logger = logger;

    /// <inheritdoc/>
    public string CustomFolder => paths.CustomCharactersDirectory;

    /// <inheritdoc/>
    public IReadOnlyList<Character> Load()
    {
        List<Character> characters =
        [
            .. Character.IncludedIds
                .Select(id => Read(
                    Path.Combine(paths.IncludedCharactersDirectory, id), id, Character.GetIncludedName(id)))
                .OfType<Character>(),
            .. ReadCustom(),
        ];

        return characters.Count > 0
            ? characters
            : throw new InvalidDataException($"There are no characters in '{paths.IncludedCharactersDirectory}'.");
    }

    private static Character? Read(string folder, string id, string name)
    {
        if (Find(folder, "idle") is not { } idle)
            return null;

        return new Character(
            id,
            name,
            idle,
            Find(folder, "walk-left") ?? idle,
            Find(folder, "walk-right") ?? idle,
            Find(folder, "held") ?? idle);
    }

    private static Uri? Find(string folder, string picture) => Extensions
        .Select(extension => Path.Combine(folder, picture + extension))
        .Where(File.Exists)
        .Select(path => new Uri(path))
        .FirstOrDefault();

    private List<Character> ReadCustom()
    {
        try
        {
            // The prefix keeps a folder named "cat" apart from the included cat.
            return
            [
                .. Directory.EnumerateDirectories(CustomFolder)
                    .Order(StringComparer.CurrentCultureIgnoreCase)
                    .Select(folder => Read(folder, $"custom:{Path.GetFileName(folder)}", Path.GetFileName(folder)))
                    .OfType<Character>(),
            ];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogReadFailed(ex, CustomFolder);
            return [];
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The characters in {Folder} cannot be read")]
    private partial void LogReadFailed(Exception exception, string folder);
}
