using DeskDuck.Core.Features.Movement;

namespace DeskDuck.Core.Features.Settings;

/// <summary>
/// The settings that can be edited in the settings window. Connection settings such as the
/// RabbitMQ password are left out on purpose, so saving this window can never change them.
/// </summary>
public sealed record UserSettings
{
    /// <summary>General settings.</summary>
    public GeneralOptions General { get; set; } = new();

    /// <summary>Movement settings.</summary>
    public DuckOptions Duck { get; set; } = new();

    /// <summary>Settings of the built-in publishers.</summary>
    public PublisherSettings Publishers { get; set; } = new();
}
