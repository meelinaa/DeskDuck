using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using CompositionObject = Windows.UI.Composition.CompositionObject;

namespace DeskDuck.Desktop.Platform;

/// <summary>A fully transparent window background, so only the duck is visible.</summary>
public sealed partial class TransparentBackdrop : SystemBackdrop
{
    /// <inheritdoc/>
    protected override void OnTargetConnected(
        ICompositionSupportsSystemBackdrop connectedTarget,
        XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);

        if (connectedTarget is CompositionObject target)
        {
            connectedTarget.SystemBackdrop =
                target.Compositor.CreateColorBrush(new Color { A = 0, R = 0, G = 0, B = 0 });
        }
    }
}
