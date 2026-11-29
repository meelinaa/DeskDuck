using System.Collections.Specialized;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Desktop.Platform;
using Microsoft.UI;
using Microsoft.UI.Xaml;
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
        this.ConfigureAsToolWindow(400, 550);

        ViewModel.Messages.CollectionChanged += OnMessagesChanged;
        Activated += OnFirstActivated;
        Closed += OnClosed;
    }

    /// <summary>Gets the view model.</summary>
    public ChatViewModel ViewModel { get; }

    /// <summary>Returns the color of the status text.</summary>
    /// <param name="isOnline">Whether the chat service is reachable.</param>
    public static SolidColorBrush GetStatusBrush(bool isOnline) => new(isOnline ? Colors.Green : Colors.Gray);

    private async void OnFirstActivated(object sender, WindowActivatedEventArgs args)
    {
        Activated -= OnFirstActivated;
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

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
            MessagesList.ScrollIntoView(ViewModel.Messages[^1]);
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        ViewModel.Messages.CollectionChanged -= OnMessagesChanged;
        ViewModel.Dispose();
    }
}
