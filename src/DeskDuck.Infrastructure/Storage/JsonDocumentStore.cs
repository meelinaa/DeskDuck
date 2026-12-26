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

    // The file exists but could not be read, for example while another program held it open. The
    // caller then started with an empty document, and the next save would overwrite everything.
    private bool _isUnread;

    /// <inheritdoc/>
    public TDocument Load()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(_path))
                {
                    TDocument? document = JsonSerializer.Deserialize(File.ReadAllText(_path), TypeInfo);
                    _isUnread = false;
                    return document ?? new TDocument();
                }
            }
            catch (JsonException ex)
            {
                LogLoadFailed(ex, _path);
                KeepBrokenFile();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogLoadFailed(ex, _path);
                _isUnread = true;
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
                // The old content is kept under another name before it is replaced. If even the
                // copy fails, nothing is written, and the next save tries again.
                if (_isUnread && File.Exists(_path))
                {
                    File.Copy(_path, _path + ".unread", overwrite: true);
                    LogKeptUnreadFile(_path);
                }

                _isUnread = false;

                // Replaced in one step, so a crash cannot leave a half-written file behind.
                string temporaryPath = _path + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(document, TypeInfo));
                File.Move(temporaryPath, _path, overwrite: true);
            }
#pragma warning disable CA1031 // Saving must never stop the app. Serializing a huge document can fail as well.
            catch (Exception ex)
#pragma warning restore CA1031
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

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "{Path} could not be read earlier; its old content is kept with the ending .unread")]
    private partial void LogKeptUnreadFile(string path);
}
