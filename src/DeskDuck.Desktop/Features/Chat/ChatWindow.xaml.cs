using System.Collections.Specialized;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Desktop.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace DeskDuck.Desktop.Features.Chat;

/// <summary>The window for chatting with the local language model.</summary>
public sealed partial class ChatWindow : Window
{
    /// <summary>Initializes a new instance of the <see cref="ChatWindow"/> class.</summary>
    /// <param name="viewModel">The view model. The window disposes it when it closes.</param>
    public ChatWindow(ChatViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;
        InitializeComponent();
        this.ConfigureAsToolWindow(500, 620);

        ViewModel.Messages.CollectionChanged += OnMessagesChanged;
        Activated += OnFirstActivated;
        Closed += OnClosed;
    }

    /// <summary>Gets the view model.</summary>
    public ChatViewModel ViewModel { get; }

    /// <summary>Returns the color of the status text. It is readable in the light and the dark theme.</summary>
    /// <param name="isOnline">Whether the chat service is reachable.</param>
    public static Brush GetStatusBrush(bool isOnline) => (Brush)Application.Current.Resources[
        isOnline ? "SystemFillColorSuccessBrush" : "TextFillColorSecondaryBrush"];

    /// <summary>Shows the button for connecting again, but not while a reply is generated.</summary>
    /// <param name="canReconnect">Whether connecting again could help.</param>
    /// <param name="isTyping">Whether a reply is generated.</param>
    public static Visibility ShowReconnect(bool canReconnect, bool isTyping) =>
        canReconnect && !isTyping ? Visibility.Visible : Visibility.Collapsed;

    private async void OnFirstActivated(object sender, WindowActivatedEventArgs args)
    {
        Activated -= OnFirstActivated;
        ScrollToEnd();
        await ViewModel.LoadModelsAsync();
    }

    private void OnInputKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;

        e.Handled = true;
        if (ViewModel.SendMessageCommand.CanExecute(null))
            ViewModel.SendMessageCommand.Execute(null);
    }

    private void OnConversationClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not ConversationItem conversation)
            return;

        ConversationsFlyout.Hide();
        ViewModel.Open(conversation.Id);
    }

    private void OnDeleteConversationClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Guid id })
            ViewModel.Delete(id);
    }

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
            ScrollToEnd();
    }

    private void ScrollToEnd() => MessagesList.ScrollIntoView(ViewModel.Messages[^1]);

    private void OnClosed(object sender, WindowEventArgs args)
    {
        ViewModel.Messages.CollectionChanged -= OnMessagesChanged;
        ViewModel.Dispose();
    }
}
