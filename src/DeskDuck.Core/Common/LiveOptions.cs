using Microsoft.Extensions.Options;

namespace DeskDuck.Core.Common;

/// <summary>
/// Holds the most recent <em>valid</em> options and signals real changes.
/// <para>
/// It closes three gaps of using <see cref="IOptionsMonitor{TOptions}"/> directly:
/// </para>
/// <list type="bullet">
///   <item>The monitor reports every reload of the settings file, even when this section is
///   unchanged. Options are compared by value here, so unrelated edits are ignored.</item>
///   <item>After an invalid edit, <see cref="IOptionsMonitor{TOptions}.CurrentValue"/> throws, which
///   would stop a background service. Here the last valid value stays in use.</item>
///   <item>A change that arrives while a service is busy is not lost, because value and change
///   signal are captured together.</item>
/// </list>
/// </summary>
/// <typeparam name="TOptions">The options type; records provide the required value equality.</typeparam>
public sealed class LiveOptions<TOptions> : IDisposable
    where TOptions : class, IEquatable<TOptions>
{
    private readonly Lock _lock = new();
    private readonly IDisposable? _registration;
    private TOptions _value;
    private TaskCompletionSource _changed = CreateSignal();

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveOptions{TOptions}"/> class.
    /// </summary>
    /// <param name="monitor">The source of the options.</param>
    /// <exception cref="OptionsValidationException">The initial options are invalid.</exception>
    public LiveOptions(IOptionsMonitor<TOptions> monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        // Subscribing first and holding the lock means a reload in between is applied afterwards.
        lock (_lock)
        {
            _registration = monitor.OnChange(Update);
            _value = monitor.CurrentValue;
        }
    }

    /// <summary>Gets the most recent valid options.</summary>
    public TOptions Value
    {
        get
        {
            lock (_lock)
            {
                return _value;
            }
        }
    }

    /// <summary>Captures the current value together with a task that completes when it changes.</summary>
    /// <returns>A consistent snapshot.</returns>
    public OptionsSnapshot<TOptions> Capture()
    {
        lock (_lock)
        {
            return new OptionsSnapshot<TOptions>(_value, _changed.Task);
        }
    }

    /// <summary>Stops listening for changes.</summary>
    public void Dispose() => _registration?.Dispose();

    private static TaskCompletionSource CreateSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void Update(TOptions options)
    {
        TaskCompletionSource changed;
        lock (_lock)
        {
            if (options.Equals(_value))
                return;

            _value = options;
            changed = _changed;
            _changed = CreateSignal();
        }

        changed.TrySetResult();
    }
}
