using System.ComponentModel.DataAnnotations;
using DeskDuck.Core.Features.Shell;

namespace DeskDuck.Core.UnitTests.Shell;

public sealed class HotkeyTests
{
    private const HotkeyModifiers CtrlAlt = HotkeyModifiers.Ctrl | HotkeyModifiers.Alt;

    [Theory]
    [InlineData("Ctrl+Alt+Shift+D", CtrlAlt | HotkeyModifiers.Shift, 'D', "Ctrl+Alt+Shift+D")]
    [InlineData(" shift + ALT + ctrl + d ", CtrlAlt | HotkeyModifiers.Shift, 'D', "Ctrl+Alt+Shift+D")]
    [InlineData("Win+5", HotkeyModifiers.Win, '5', "Win+5")]
    [InlineData("Ctrl+F1", HotkeyModifiers.Ctrl, 0x70, "Ctrl+F1")]
    [InlineData("Alt+f24", HotkeyModifiers.Alt, 0x87, "Alt+F24")]
    [InlineData("Ctrl+F", HotkeyModifiers.Ctrl, 'F', "Ctrl+F")]
    public void ValidHotkey_IsRead(string text, HotkeyModifiers modifiers, int key, string normalized)
    {
        Assert.True(HotkeyGesture.TryParse(text, out HotkeyGesture? gesture));

        Assert.Equal((modifiers, key), (gesture.Modifiers, gesture.VirtualKey));
        Assert.Equal(normalized, gesture.ToString());
        Assert.Equal(gesture, HotkeyGesture.Create(modifiers, key));
    }

    // A hotkey without Ctrl, Alt or Win would block this key in every application.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("D")]
    [InlineData("F5")]
    [InlineData("Shift+D")]
    [InlineData("Ctrl")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Ctrl+D")]
    [InlineData("Strg+D")]
    [InlineData("None+D")]
    [InlineData("3+D")]
    [InlineData("Ctrl+D+E")]
    [InlineData("Ctrl+Ä")]
    [InlineData("Ctrl+F0")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+F-1")]
    [InlineData("Ctrl+Enter")]
    [InlineData("Ctrl++")]
    // Their character codes are those of F12 to F15. Previously "Ctrl+{" registered Ctrl+F12.
    [InlineData("Ctrl+{")]
    [InlineData("Ctrl+|")]
    [InlineData("Ctrl+}")]
    [InlineData("Ctrl+~")]
    public void InvalidHotkey_IsRejected(string? text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out HotkeyGesture? gesture));
        Assert.Null(gesture);
    }

    // Tab, Enter and the modifier keys themselves have to keep their function in the settings.
    [Theory]
    [InlineData(0x09)]
    [InlineData(0x0D)]
    [InlineData(0x11)]
    [InlineData(0x12)]
    [InlineData(0x1B)]
    public void OtherKeys_AreNotPartOfAHotkey(int key) => Assert.Null(HotkeyGesture.Create(CtrlAlt, key));

    [Theory]
    [InlineData(true, "Ctrl+D", true)]
    [InlineData(true, "D", false)]
    [InlineData(false, "D", true)]
    public void Options_OnlyCheckHotkeysThatAreTurnedOn(bool isEnabled, string hotkey, bool isValid)
    {
        HotkeyOptions[] variants =
        [
            new HotkeyOptions { BringBackEnabled = isEnabled, BringBack = hotkey },
            new HotkeyOptions { MenuEnabled = isEnabled, Menu = hotkey },
        ];

        Assert.All(variants, options => Assert.Equal(
            isValid, Validator.TryValidateObject(options, new ValidationContext(options), null)));
    }
}
