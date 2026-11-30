using System.Text.Json.Serialization;

namespace DeskDuck.Core.Features.Shell;

/// <summary>The windows of the application.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WindowKind>))]
public enum WindowKind
{
    /// <summary>The chat.</summary>
    Chat,

    /// <summary>The notifications and "do not disturb".</summary>
    Notifications,

    /// <summary>The focus timer and the reminders.</summary>
    Timers,

    /// <summary>The settings.</summary>
    Settings,
}

/// <summary>Controls the windows of the application. All members can be called from any thread.</summary>
public interface IAppShell
{
    /// <summary>Opens a window, or brings it to the front when it is already open.</summary>
    /// <param name="window">The window.</param>
    void Open(WindowKind window);

    /// <summary>Moves the character to the center of the main monitor.</summary>
    void BringBackCharacter();

    /// <summary>Closes all windows and ends the application.</summary>
    void Shutdown();
}
