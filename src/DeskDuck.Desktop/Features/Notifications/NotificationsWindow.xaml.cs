using DeskDuck.Core.Features.Notifications;
using DeskDuck.Desktop.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeskDuck.Desktop.Features.Notifications;

/// <summary>The window with the history, the rules for senders and "do not disturb".</summary>
public sealed partial class NotificationsWindow : Window
{
    /// <summary>Initializes a new instance of the <see cref="NotificationsWindow"/> class.</summary>
    /// <param name="viewModel">The view model. The window disposes it when it closes.</param>
    public NotificationsWindow(HistoryViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ViewModel = viewModel;
        InitializeComponent();
        this.ConfigureAsToolWindow(480, 680);
        Closed += (_, _) => ViewModel.Dispose();
    }

    /// <summary>Gets the view model.</summary>
    public HistoryViewModel ViewModel { get; }

    /// <summary>Returns the color and the symbol for the result of a change.</summary>
    /// <param name="hasFailed">Whether the change failed.</param>
    public static InfoBarSeverity GetSeverity(bool hasFailed) =>
        hasFailed ? InfoBarSeverity.Error : InfoBarSeverity.Success;

    private void OnNormalClick(object sender, RoutedEventArgs e) => SetRule(sender, SenderMode.Normal);

    private void OnImportantClick(object sender, RoutedEventArgs e) => SetRule(sender, SenderMode.Important);

    private void OnMutedClick(object sender, RoutedEventArgs e) => SetRule(sender, SenderMode.Muted);

    private void SetRule(object sender, SenderMode mode)
    {
        if (sender is FrameworkElement { Tag: string source })
            ViewModel.SetRule(source, mode);
    }
}
