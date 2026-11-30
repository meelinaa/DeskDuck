using System.Diagnostics.CodeAnalysis;
using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Reminders;
using DeskDuck.Desktop.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace DeskDuck.Desktop.Features.Timers;

/// <summary>The window with the focus timer and the reminders. Both also work while it is closed.</summary>
public sealed partial class TimersWindow : Window
{
    /// <summary>Initializes a new instance of the <see cref="TimersWindow"/> class.</summary>
    /// <param name="focus">The view model of the focus timer. The window disposes it when it closes.</param>
    /// <param name="reminders">The view model of the reminders. The window disposes it when it closes.</param>
    public TimersWindow(FocusViewModel focus, RemindersViewModel reminders)
    {
        ArgumentNullException.ThrowIfNull(focus);
        ArgumentNullException.ThrowIfNull(reminders);

        Focus = focus;
        Reminders = reminders;
        InitializeComponent();
        this.ConfigureAsToolWindow(460, 780);

        Closed += (_, _) =>
        {
            Focus.Dispose();
            Reminders.Dispose();
        };
    }

    /// <summary>Gets the view model of the focus timer.</summary>
    public FocusViewModel Focus { get; }

    /// <summary>Gets the view model of the reminders.</summary>
    public RemindersViewModel Reminders { get; }

    /// <summary>Returns the color of the ring: the accent color for focus, green for breaks.</summary>
    /// <param name="isBreak">Whether this is a break.</param>
    public static Brush GetRingBrush(bool isBreak) => (Brush)Application.Current.Resources[
        isBreak ? "SystemFillColorSuccessBrush" : "AccentFillColorDefaultBrush"];

    /// <summary>Converts a value for controls with three states.</summary>
    /// <param name="value">The value.</param>
    public static bool? ToNullable(bool value) => value;

    [SuppressMessage(
        "Major Code Smell",
        "S1144:Unused private types or members should be removed",
        Justification = "Used in the XAML file, which dotnet format does not know.")]
    private void SetIsAtTime(bool? value) => Reminders.IsAtTime = value == true;
}
