using Microsoft.Extensions.Logging;

namespace DeskDuck.Cli;

/// <summary>
/// Shows warnings and errors of the services as one line. On the command line, the cause helps
/// more than a long list of method calls.
/// </summary>
/// <param name="error">The output for errors. It belongs to the caller.</param>
internal sealed class ErrorLogger(TextWriter error) : ILoggerProvider, ILogger
{
    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => this;

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

    /// <inheritdoc/>
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
            return;

        string text = formatter(state, exception);
        error.WriteLine(exception is null ? text : $"{text}: {exception.GetBaseException().Message}");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // There is nothing to release.
    }
}
