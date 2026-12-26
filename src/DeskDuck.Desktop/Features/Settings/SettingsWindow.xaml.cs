using System.Diagnostics.CodeAnalysis;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Desktop.Common;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;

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
        this.ConfigureAsToolWindow(760, 720);

        Navigation.SelectedItem = Navigation.MenuItems[0];
        Activated += OnFirstActivated;
    }

    /// <summary>Gets the view model.</summary>
    public SettingsViewModel ViewModel { get; }

    /// <summary>Converts an address to a picture.</summary>
    /// <param name="address">The address of the picture.</param>
    public static BitmapImage ToPicture(Uri address) => new(address);

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private async void OnFirstActivated(object sender, WindowActivatedEventArgs args)
    {
        Activated -= OnFirstActivated;
        await ViewModel.LoadAutostartAsync();
    }

    [SuppressMessage(
        "Minor Code Smell",
        "S2325:Methods and properties that don't access instance data should be static",
        Justification = "It uses the controls from the XAML file, which dotnet format does not know.")]
    private void OnPageSelected(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        string? selected = (args.SelectedItem as FrameworkElement)?.Tag as string;
        foreach (StackPanel page in (StackPanel[])
            [GeneralPage, CharacterPage, NotificationPage, PublisherPage, BrokerPage, HotkeyPage])
        {
            page.Visibility = page.Name == selected ? Visibility.Visible : Visibility.Collapsed;
        }

        Pages.ChangeView(null, 0, null, disableAnimation: true);
    }

    /// <summary>Takes over the pressed keys as the new hotkey.</summary>
    [SuppressMessage(
        "Minor Code Smell",
        "S2325:Methods and properties that don't access instance data should be static",
        Justification = "XAML can only use instance methods for events.")]
    private void OnHotkeyDown(object sender, KeyRoutedEventArgs e)
    {
        HotkeyModifiers modifiers =
            (IsDown(VirtualKey.Control) ? HotkeyModifiers.Ctrl : HotkeyModifiers.None)
            | (IsDown(VirtualKey.Menu) ? HotkeyModifiers.Alt : HotkeyModifiers.None)
            | (IsDown(VirtualKey.Shift) ? HotkeyModifiers.Shift : HotkeyModifiers.None)
            | (IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows)
                ? HotkeyModifiers.Win
                : HotkeyModifiers.None);

        // All other keys keep their function. Otherwise, the box could not be left with Tab.
        if (HotkeyGesture.Create(modifiers, (int)e.Key) is not { } gesture)
            return;

        e.Handled = true;
        ((TextBox)sender).Text = gesture.ToString();
    }

    private async void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        string folder = ViewModel.Character.CustomFolder;
        Directory.CreateDirectory(folder);
        await Launcher.LaunchFolderPathAsync(folder);
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => ViewModel.Character.Refresh();

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (await ViewModel.SaveAsync())
            Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();
}
