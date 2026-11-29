using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Infrastructure.Configuration;

namespace DeskDuck.Infrastructure.Settings;

/// <summary>
/// Stores the user's settings in a JSON file. Saving changes only the edited values. Everything
/// else in the file is kept, including sections this class does not know.
/// </summary>
internal sealed class JsonSettingsRepository(AppPaths paths) : ISettingsRepository
{
    // The configuration system ignores case, so "publishers" and "Publishers" are the same key.
    // If both were written, the application could not start anymore.
    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };

    // The configuration system also accepts comments and trailing commas.
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,

        // Keeps umlauts readable. This is safe, because the file is never part of a web page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // Prevents two saves from using the same temporary file.
    private readonly Lock _saveLock = new();

    /// <inheritdoc/>
    public UserSettings Load() => Execute(() =>
    {
        JsonObject settings = Read(paths.DefaultSettingsFile);
        Merge(settings, Read(paths.UserSettingsFile));
        return settings.Deserialize(SettingsJsonContext.Default.UserSettings) ?? new UserSettings();
    });

    /// <inheritdoc/>
    public void Save(UserSettings settings)
    {
        lock (_saveLock)
        {
            Execute(() =>
            {
                // If the existing file cannot be read, this throws before anything is overwritten.
                JsonObject stored = Read(paths.UserSettingsFile);
                JsonNode changes = JsonSerializer.SerializeToNode(
                    settings, SettingsJsonContext.Default.UserSettings)!;

                Merge(stored, changes.AsObject());
                Write(paths.UserSettingsFile, stored.ToJsonString(WriteOptions));
                return true;
            });
        }
    }

    private static JsonObject Read(string path)
    {
        if (!File.Exists(path))
            return new JsonObject(NodeOptions);

        return JsonNode.Parse(File.ReadAllText(path), NodeOptions, DocumentOptions) as JsonObject
            ?? throw new JsonException($"'{path}' does not contain a JSON object.");
    }

    /// <summary>Copies all values from <paramref name="changes"/> and keeps everything else.</summary>
    private static void Merge(JsonObject target, JsonObject changes)
    {
        foreach ((string key, JsonNode? value) in changes)
        {
            if (value is JsonObject changedSection && target[key] is JsonObject existingSection)
                Merge(existingSection, changedSection);
            else if (value is not null)
                target[key] = value.DeepClone();
        }
    }

    /// <summary>
    /// Writes a temporary file first and then replaces the original in one step. Neither a crash
    /// nor the automatic reload can ever see a half-written file.
    /// </summary>
    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        string temporaryPath = path + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, content);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private T Execute<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex
            is IOException
            or UnauthorizedAccessException
            or JsonException
            or ArgumentException
            or InvalidOperationException)
        {
            throw new SettingsException($"Datei: {paths.UserSettingsFile} ({ex.Message})", ex);
        }
    }
}
