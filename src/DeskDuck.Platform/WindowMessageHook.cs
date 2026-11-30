namespace DeskDuck.Platform;

/// <summary>A message that Windows sent to a window.</summary>
/// <param name="Id">The kind of message.</param>
/// <param name="WParam">The first parameter.</param>
/// <param name="LParam">The second parameter.</param>
internal readonly record struct WindowMessage(uint Id, nint WParam, nint LParam);

/// <summary>Receives the Windows messages of a window, for example hotkeys.</summary>
internal sealed class WindowMessageHook : IDisposable
{
    private const nuint SubclassId = 1;

    private readonly nint _window;
    private readonly Func<WindowMessage, bool> _handler;

    // Windows only holds a raw pointer. Without this field, the delegate would be garbage collected
    // and the next message would crash the application.
    private readonly NativeMethods.SubclassProcedure _procedure;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowMessageHook"/> class.
    /// </summary>
    /// <param name="window">The window handle.</param>
    /// <param name="handler">Gets each message; returns <c>true</c> when it is handled.</param>
    public WindowMessageHook(nint window, Func<WindowMessage, bool> handler)
    {
        _window = window;
        _handler = handler;
        _procedure = OnMessage;
        IsActive = NativeMethods.SetWindowSubclass(_window, _procedure, SubclassId, 0);
    }

    /// <summary>Gets a value indicating whether messages are received.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Stops receiving messages.</summary>
    public void Dispose()
    {
        if (!IsActive)
            return;

        IsActive = false;
        NativeMethods.RemoveWindowSubclass(_window, _procedure, SubclassId);
    }

    private nint OnMessage(
        nint window, uint message, nint wParam, nint lParam, nuint subclassId, nuint referenceData) =>
        _handler(new WindowMessage(message, wParam, lParam))
            ? 0
            : NativeMethods.DefSubclassProc(window, message, wParam, lParam);
}
