namespace DeskDuck.Core.Features.Settings;

/// <summary>The settings could not be read or written.</summary>
public sealed class SettingsException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="SettingsException"/> class.</summary>
    public SettingsException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SettingsException"/> class.</summary>
    /// <param name="message">What went wrong.</param>
    public SettingsException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SettingsException"/> class.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The technical cause.</param>
    public SettingsException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
