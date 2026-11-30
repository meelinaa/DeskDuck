using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DeskDuck.Infrastructure.Settings;

/// <summary>Reads, combines and writes settings files.</summary>
internal static class SettingsDocument
{
    /// <summary>The values that are stored in encrypted form.</summary>
    internal static readonly IReadOnlyList<string[]> SecretPaths =
        [["Publishers", "Weather", "ApiKey"], ["RabbitMQ", "Password"]];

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

    /// <summary>Reads a file. A missing file is an empty document.</summary>
    /// <param name="path">The file.</param>
    public static JsonObject Read(string path) =>
        File.Exists(path) ? Parse(File.ReadAllText(path), path) : new JsonObject(NodeOptions);

    /// <summary>Reads a text.</summary>
    /// <param name="json">The text.</param>
    /// <param name="name">The name for error messages.</param>
    public static JsonObject Parse(string json, string name) =>
        JsonNode.Parse(json, NodeOptions, DocumentOptions) as JsonObject
            ?? throw new JsonException($"'{name}' does not contain a JSON object.");

    /// <summary>
    /// Writes a temporary file first and then replaces the original in one step. Neither a crash
    /// nor the automatic reload can ever see a half-written file.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="document">The content.</param>
    public static void Write(string path, JsonObject document)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        string temporaryPath = path + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, document.ToJsonString(WriteOptions));
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    /// <summary>Copies all values from <paramref name="changes"/> and keeps everything else.</summary>
    /// <param name="target">The document to change.</param>
    /// <param name="changes">The new values.</param>
    public static void Merge(JsonObject target, JsonObject changes)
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
    /// Removes all values that are the same as the defaults. Improved defaults of a later version
    /// then also apply to existing users.
    /// </summary>
    /// <param name="target">The document to change.</param>
    /// <param name="defaults">The defaults.</param>
    public static void RemoveDefaults(JsonObject target, JsonObject defaults)
    {
        foreach (string key in target.Select(property => property.Key).ToList())
        {
            if (defaults[key] is not { } standard)
                continue;

            if (target[key] is JsonObject section && standard is JsonObject standardSection)
            {
                RemoveDefaults(section, standardSection);
                if (section.Count == 0)
                    target.Remove(key);
            }
            else if (JsonNode.DeepEquals(target[key], standard))
            {
                target.Remove(key);
            }
        }
    }

    /// <summary>Returns a text value, or <c>null</c> when it does not exist.</summary>
    /// <param name="document">The document.</param>
    /// <param name="path">The sections and the name of the value.</param>
    public static string? GetText(JsonObject document, string[] path) =>
        FindSection(document, path)?[path[^1]] is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    /// <summary>Replaces an existing value.</summary>
    /// <param name="document">The document.</param>
    /// <param name="path">The sections and the name of the value.</param>
    /// <param name="text">The new text.</param>
    public static void SetText(JsonObject document, string[] path, string text)
    {
        if (FindSection(document, path) is { } section)
            section[path[^1]] = text;
    }

    private static JsonObject? FindSection(JsonObject document, string[] path) => path[..^1].Aggregate(
        (JsonObject?)document, (section, name) => section?[name] as JsonObject);
}
