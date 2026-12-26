namespace DeskDuck.Core.Common;

/// <summary>
/// Keeps one document between two starts, for example the reminders. Problems are logged and
/// never thrown, because the app also works without its stored data.
/// </summary>
/// <typeparam name="TDocument">The type of the document.</typeparam>
public interface IDocumentStore<TDocument>
    where TDocument : class, new()
{
    /// <summary>Loads the document. It is empty when nothing is stored or nothing can be read.</summary>
    TDocument Load();

    /// <summary>Replaces the stored document.</summary>
    /// <param name="document">The new content.</param>
    void Save(TDocument document);
}
