namespace DeskDuck.Core.Features.Shell;

/// <summary>Controls whether the app starts together with Windows.</summary>
public interface IAutostart
{
    /// <summary>Returns whether the app starts together with Windows.</summary>
    Task<bool> IsEnabledAsync();

    /// <summary>Turns the automatic start on or off.</summary>
    /// <param name="isEnabled">The wanted state.</param>
    /// <returns>
    /// The state afterwards. It can be different, because users can also turn the automatic start
    /// off in Windows. An app must not change that.
    /// </returns>
    Task<bool> SetEnabledAsync(bool isEnabled);
}
