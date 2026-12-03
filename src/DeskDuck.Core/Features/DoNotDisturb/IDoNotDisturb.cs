namespace DeskDuck.Core.Features.DoNotDisturb;

/// <summary>Decides whether notifications are held back. All members are thread-safe.</summary>
public interface IDoNotDisturb
{
    /// <summary>Raised when <see cref="State"/> has changed, possibly on a background thread.</summary>
    event Action? Changed;

    /// <summary>Gets the state at the time of the last change or <see cref="Refresh"/>.</summary>
    DoNotDisturbState State { get; }

    /// <summary>Gets a value indicating whether notifications are held back.</summary>
    bool IsActive => State is not DoNotDisturbOff;

    /// <summary>Turns it on.</summary>
    /// <param name="duration">How long, or <c>null</c> until it is turned off.</param>
    void TurnOn(TimeSpan? duration = null);

    /// <summary>
    /// Turns it off. If the quiet time or a full-screen application is the reason, it stays off
    /// until that reason is gone or another one begins, for example the quiet time during a game.
    /// </summary>
    void TurnOff();

    /// <summary>Tells whether a focus phase is running that should not be disturbed.</summary>
    /// <param name="isFocusing">Whether the phase is running.</param>
    void SetFocus(bool isFocusing);

    /// <summary>Checks the time and the running applications again.</summary>
    void Refresh();
}

/// <summary>Detects whether the user is busy with something that fills the screen.</summary>
public interface IFullScreenDetector
{
    /// <summary>Returns whether a presentation, a game or another full-screen application is running.</summary>
    bool IsFullScreen();
}
