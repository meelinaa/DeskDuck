using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace DeskDuck.Desktop.Common;

/// <summary>Functions for data binding in XAML.</summary>
public static class Ui
{
    /// <summary>Converts a color such as "#8B0000" to a brush. Invalid colors become black.</summary>
    /// <param name="hex">The color.</param>
    public static SolidColorBrush ToBrush(string hex)
    {
        ReadOnlySpan<char> digits = hex.AsSpan().TrimStart('#');

        if (digits.Length != 6
            || !int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
        {
            return new SolidColorBrush(Colors.Black);
        }

        return new SolidColorBrush(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    /// <summary>Shows an element when the value is <c>false</c>.</summary>
    /// <param name="value">The value.</param>
    public static Visibility ShowUnless(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Returns the opposite.</summary>
    /// <param name="value">The value.</param>
    public static bool Not(bool value) => !value;
}
