namespace DeskDuck.Core.Features.Chat;

/// <summary>Settings of the chat. Bound to the "Chat" section.</summary>
public sealed record ChatOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Chat";

    /// <summary>Whether conversations are kept after the window is closed.</summary>
    public bool SaveConversations { get; set; } = true;

    /// <summary>
    /// Whether the language model may ask for values of this computer, for example the battery
    /// level. It can only read them.
    /// </summary>
    public bool UseTools { get; set; } = true;
}
