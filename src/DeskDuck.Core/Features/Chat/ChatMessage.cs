using CommunityToolkit.Mvvm.ComponentModel;

namespace DeskDuck.Core.Features.Chat;

/// <summary>
/// A message in the chat. It only holds data; colors and alignment are defined in the user interface.
/// </summary>
public sealed partial class ChatMessage : ObservableObject
{
    /// <summary>Gets or sets the text. It grows while a reply is streamed.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Gets a value indicating whether the user wrote the message.</summary>
    public bool IsUser { get; init; }

    /// <summary>
    /// Gets or sets a value indicating whether the language model gets to see the message.
    /// The greeting and error messages are only meant for the user.
    /// </summary>
    public bool IsPartOfConversation { get; set; } = true;
}
