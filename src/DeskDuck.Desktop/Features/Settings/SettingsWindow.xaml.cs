using DeskDuck.Core.Features.Settings;
using DeskDuck.Desktop.Platform;
using Microsoft.UI.Xaml;

namespace DeskDuck.Desktop.Features.Settings;

/// <summary>The settings window. It stays open when saving fails, so no input is lost.</summary>
public sealed partial class SettingsWindow : Window
{
    /// <summary>Initializes a new instance of the <see cref="SettingsWindow"/> class.</summary>
    /// <param name="viewModel">The view model with the loaded settings.</param>
    public SettingsWindow(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        this.ConfigureAsToolWindow(420, 600);
    }

    /// <summary>Gets the view model.</summary>
    public SettingsViewModel ViewModel { get; }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Save())
            Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();
}
