using System.ComponentModel;
using System.Runtime.InteropServices;
using DeskDuck.Core.Features.Shell;

namespace DeskDuck.Platform;

/// <summary>
/// Hotkeys that work no matter which application is active. Use it on the thread that created
/// the window.
/// </summary>
/// <param name="window">The window that receives the messages.</param>
internal sealed class HotkeyRegistry(nint window) : IDisposable
{
    private const uint NoRepeatModifier = 0x4000;
    private const int FirstId = 1337;

    private readonly Dictionary<int, Action> _actions = [];

    /// <summary>Registers a hotkey.</summary>
    /// <param name="gesture">The keys.</param>
    /// <param name="action">What the hotkey does.</param>
    /// <exception cref="Win32Exception">Windows refused the hotkey, usually because another application uses it.</exception>
    public void Add(HotkeyGesture gesture, Action action)
    {
        int id = FirstId + _actions.Count;

        // Without "no repeat", holding down the keys would trigger the action many times.
        uint modifiers = (uint)gesture.Modifiers | NoRepeatModifier;
        if (!NativeMethods.RegisterHotKey(window, id, modifiers, (uint)gesture.VirtualKey))
            throw new Win32Exception(Marshal.GetLastPInvokeError());

        _actions.Add(id, action);
    }

    /// <summary>Runs the action of a hotkey if the message belongs to one.</summary>
    /// <param name="message">The message.</param>
    /// <returns><c>true</c> when it was a hotkey.</returns>
    public bool Handle(WindowMessage message)
    {
        if (message.Id != NativeMethods.HotkeyMessage
            || !_actions.TryGetValue((int)message.WParam, out Action? action))
        {
            return false;
        }

        action();
        return true;
    }

    /// <summary>Releases all hotkeys.</summary>
    public void Clear()
    {
        foreach (int id in _actions.Keys)
            NativeMethods.UnregisterHotKey(window, id);

        _actions.Clear();
    }

    /// <summary>Releases all hotkeys.</summary>
    public void Dispose() => Clear();
}
