using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using DeskDuck.Core.Common;
using DeskDuck.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Infrastructure.Storage;

/// <summary>
/// Stores a document as a JSON file in the data folder. A file that cannot be read is renamed and
/// kept, so its content is not lost when a new document is saved.
/// </summary>
internal sealed partial class JsonDocumentStore<TDocument>(
    AppPaths paths,
    string fileName,
    ILogger logger) : IDocumentStore<TDocument>
    where TDocument : class, new()
{
    private static readonly JsonTypeInfo<TDocument> TypeInfo =
        StorageJsonContext.Default.Options.GetTypeInfo<TDocument>();

    private readonly Lock _lock = new();
    private readonly ILogger _logger = logger;
    private readonly string _path = Path.Combine(paths.DataDirectory, fileName);

    /// <inheritdoc/>
    public TDocument Load()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(_path))
                    return JsonSerializer.Deserialize(File.ReadAllText(_path), TypeInfo) ?? new TDocument();
            }
            catch (JsonException ex)
            {
                LogLoadFailed(ex, _path);
                KeepBrokenFile();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogLoadFailed(ex, _path);
            }

            return new TDocument();
        }
    }

    /// <inheritdoc/>
    public void Save(TDocument document)
    {
        lock (_lock)
        {
            try
            {
                // Replaced in one step, so a crash cannot leave a half-written file behind.
                string temporaryPath = _path + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(document, TypeInfo));
                File.Move(temporaryPath, _path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogSaveFailed(ex, _path);
            }
        }
    }

    private void KeepBrokenFile()
    {
        try
        {
            File.Move(_path, _path + ".broken", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogSaveFailed(ex, _path);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Path} cannot be read; starting with an empty document")]
    private partial void LogLoadFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Path} cannot be written")]
    private partial void LogSaveFailed(Exception exception, string path);
}
