using DeskDuck.Core.Features.Chat;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeskDuck.Desktop.Features.Chat;

/// <summary>Selects the bubble for a chat message: right for the user, left for the assistant.</summary>
public sealed partial class ChatMessageTemplateSelector : DataTemplateSelector
{
    /// <summary>Gets or sets the bubble for messages from the user.</summary>
    public DataTemplate? UserTemplate { get; set; }

    /// <summary>Gets or sets the bubble for messages from the assistant.</summary>
    public DataTemplate? AssistantTemplate { get; set; }

    /// <inheritdoc/>
    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container)
    {
        if (item is ChatMessage message)
            return message.IsUser ? UserTemplate : AssistantTemplate;

        return base.SelectTemplateCore(item, container);
    }
}
