using DeskDuck.Core.Common;
using Microsoft.Extensions.Options;

namespace DeskDuck.TestSupport;

/// <summary>An options monitor whose value is set by the test.</summary>
public sealed class TestOptionsMonitor<TOptions>(TOptions initial) : IOptionsMonitor<TOptions>
    where TOptions : class, IEquatable<TOptions>
{
    private readonly List<Action<TOptions, string?>> _listeners = [];
    private TOptions _current = initial;

    /// <summary>When set, reading the current value fails like after an invalid edit of the file.</summary>
    public Exception? ReadError { get; set; }

    public int ListenerCount => _listeners.Count;

    public TOptions CurrentValue => ReadError is null ? _current : throw ReadError;

    public TOptions Get(string? name) => CurrentValue;

    public IDisposable OnChange(Action<TOptions, string?> listener)
    {
        _listeners.Add(listener);
        return new Registration(() => _listeners.Remove(listener));
    }

    /// <summary>Reports a reload, also when the value is the same as before. The real monitor does this too.</summary>
    public void Reload(TOptions value)
    {
        _current = value;
        foreach (Action<TOptions, string?> listener in _listeners.ToArray())
            listener(value, Options.DefaultName);
    }

    public LiveOptions<TOptions> ToLiveOptions() => new(this);

    private sealed class Registration(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}
