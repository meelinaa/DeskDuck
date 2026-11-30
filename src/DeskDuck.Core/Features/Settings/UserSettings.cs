using System.Text.Json.Serialization;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Shell;

namespace DeskDuck.Core.Features.Settings;

/// <summary>
/// The settings that can be changed in the app. Each property has the name of its configuration
/// section.
/// </summary>
public sealed record UserSettings
{
    /// <summary>General settings.</summary>
    public GeneralOptions General { get; set; } = new();

    /// <summary>Movement settings.</summary>
    public DuckOptions Duck { get; set; } = new();

    /// <summary>Settings of the built-in publishers.</summary>
    public PublisherSettings Publishers { get; set; } = new();

    /// <summary>Display time and sender rules.</summary>
    public NotificationOptions Notifications { get; set; } = new();

    /// <summary>When notifications are held back automatically.</summary>
    public DoNotDisturbOptions DoNotDisturb { get; set; } = new();

    /// <summary>Settings of the focus timer.</summary>
    public FocusOptions Focus { get; set; } = new();

    /// <summary>The hotkeys.</summary>
    public HotkeyOptions Hotkeys { get; set; } = new();

    /// <summary>Settings of the chat.</summary>
    public ChatOptions Chat { get; set; } = new();

    /// <summary>The connection for notifications from other programs.</summary>
    [JsonPropertyName(BrokerOptions.SectionName)]
    public BrokerOptions Broker { get; set; } = new();
}
