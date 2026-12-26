using DeskDuck.Core.Features.DoNotDisturb;

namespace DeskDuck.Platform;

/// <summary>Asks Windows whether notifications would disturb the user right now.</summary>
internal sealed class FullScreenDetector : IFullScreenDetector
{
    private const int Busy = 2;
    private const int FullScreenGame = 3;
    private const int Presentation = 4;

    /// <inheritdoc/>
    public bool IsFullScreen() =>
        NativeMethods.SHQueryUserNotificationState(out int state) == 0
        && state is Busy or FullScreenGame or Presentation;
}
