using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace DeskDuck.TestSupport;

/// <summary>A log entry recorded by <see cref="ListLogger{T}"/>.</summary>
public sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

/// <summary>A logger that records all entries.</summary>
public sealed class ListLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();

    public IReadOnlyCollection<LogEntry> Entries => _entries;

    public int Count(LogLevel level) => _entries.Count(entry => entry.Level == level);

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        _entries.Enqueue(new LogEntry(logLevel, formatter(state, exception), exception));
    }
}
