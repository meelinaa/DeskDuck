namespace DeskDuck.Core.Features.Shell;

/// <summary>Opens the other windows of the application and closes the application.</summary>
public interface IDuckWindowManager
{
    /// <summary>Opens the chat window, or brings it to the front when it is already open.</summary>
    void OpenChatWindow();

    /// <summary>Opens the settings window, or brings it to the front when it is already open.</summary>
    void OpenSettingsWindow();

    /// <summary>Closes all windows and ends the application.</summary>
    void Shutdown();
}
