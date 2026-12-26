using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace DeskDuck.Core.Features.Shell;

/// <summary>The keys that are held down for a hotkey. The values are those of Windows.</summary>
[Flags]
public enum HotkeyModifiers
{
    /// <summary>No additional key.</summary>
    None = 0,

    /// <summary>The Alt key.</summary>
    Alt = 1,

    /// <summary>The control key.</summary>
    Ctrl = 2,

    /// <summary>The shift key.</summary>
    Shift = 4,

    /// <summary>The Windows key.</summary>
    Win = 8,
}

/// <summary>
/// A hotkey such as "Ctrl+Alt+Shift+D". Letters, digits and function keys are allowed. At least
/// one of Ctrl, Alt and Win is needed. Otherwise the key could not be used for typing anymore.
/// </summary>
public sealed record HotkeyGesture
{
    private const int FirstFunctionKey = 0x70;
    private const int FunctionKeyCount = 24;

    private static readonly HotkeyModifiers[] Order =
        [HotkeyModifiers.Ctrl, HotkeyModifiers.Alt, HotkeyModifiers.Shift, HotkeyModifiers.Win];

    private HotkeyGesture(HotkeyModifiers modifiers, int virtualKey)
    {
        Modifiers = modifiers;
        VirtualKey = virtualKey;
    }

    /// <summary>Gets the keys that are held down.</summary>
    public HotkeyModifiers Modifiers { get; }

    /// <summary>Gets the key code of Windows.</summary>
    public int VirtualKey { get; }

    /// <summary>Creates a gesture from pressed keys.</summary>
    /// <param name="modifiers">The keys that are held down.</param>
    /// <param name="virtualKey">The key code of Windows.</param>
    /// <returns>The gesture, or <c>null</c> when it is not allowed.</returns>
    public static HotkeyGesture? Create(HotkeyModifiers modifiers, int virtualKey) =>
        (modifiers & ~HotkeyModifiers.Shift) != HotkeyModifiers.None && GetKeyName(virtualKey) is not null
            ? new HotkeyGesture(modifiers, virtualKey)
            : null;

    /// <summary>Reads a gesture. Upper and lower case do not matter.</summary>
    /// <param name="text">The text, for example "Ctrl+Alt+Shift+D".</param>
    /// <param name="gesture">The gesture.</param>
    /// <returns><c>false</c> when the text is not a valid gesture.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out HotkeyGesture? gesture)
    {
        gesture = null;
        string[] parts = (text ?? string.Empty).Split('+', StringSplitOptions.TrimEntries);

        HotkeyModifiers modifiers = HotkeyModifiers.None;
        foreach (string part in parts[..^1])
        {
            HotkeyModifiers modifier = Order.FirstOrDefault(
                value => value.ToString().Equals(part, StringComparison.OrdinalIgnoreCase));

            // Unknown or used twice.
            if (modifier == HotkeyModifiers.None || modifiers.HasFlag(modifier))
                return false;

            modifiers |= modifier;
        }

        gesture = Create(modifiers, GetVirtualKey(parts[^1].ToUpperInvariant()));
        return gesture is not null;
    }

    /// <summary>Returns the gesture in the form that <see cref="TryParse"/> reads.</summary>
    public override string ToString() => string.Join(
        '+',
        [.. Order.Where(value => Modifiers.HasFlag(value)).Select(value => value.ToString()), GetKeyName(VirtualKey)!]);

    private static string? GetKeyName(int virtualKey)
    {
        if (virtualKey is (>= 'A' and <= 'Z') or (>= '0' and <= '9'))
            return ((char)virtualKey).ToString();

        int number = virtualKey - FirstFunctionKey + 1;
        return number is >= 1 and <= FunctionKeyCount
            ? string.Create(CultureInfo.InvariantCulture, $"F{number}")
            : null;
    }

    private static int GetVirtualKey(string name)
    {
        // Only letters and digits have their own character as key code. Previously "{" became F12.
        if (name.Length == 1)
            return name[0] is (>= 'A' and <= 'Z') or (>= '0' and <= '9') ? name[0] : 0;

        return name.StartsWith('F')
            && int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number is >= 1 and <= FunctionKeyCount
                ? FirstFunctionKey + number - 1
                : 0;
    }
}
