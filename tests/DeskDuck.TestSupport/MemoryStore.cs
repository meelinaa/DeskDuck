using DeskDuck.Core.Common;

namespace DeskDuck.TestSupport;

/// <summary>A document store without a file.</summary>
public sealed class MemoryStore<TDocument> : IDocumentStore<TDocument>
    where TDocument : class, new()
{
    /// <summary>Gets or sets the stored document.</summary>
    public TDocument Document { get; set; } = new();

    public int SaveCount { get; private set; }

    public TDocument Load() => Document;

    public void Save(TDocument document)
    {
        Document = document;
        SaveCount++;
    }
}
