namespace DeskDuck.Desktop.Platform;

/// <summary>Detects whether the application is already running for the current user.</summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;

    /// <summary>Initializes a new instance of the <see cref="SingleInstance"/> class.</summary>
    /// <param name="name">The name that all instances share.</param>
    public SingleInstance(string name)
    {
        _mutex = new Mutex(initiallyOwned: false, $@"Local\{name}.SingleInstance", out bool isNew);
        IsFirst = isNew;
    }

    /// <summary>Gets a value indicating whether this is the only running instance.</summary>
    public bool IsFirst { get; }

    /// <summary>Allows the next instance to start.</summary>
    public void Dispose() => _mutex.Dispose();
}
