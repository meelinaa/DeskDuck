using System.Diagnostics.CodeAnalysis;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Desktop.Common;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace DeskDuck.Desktop.Features.Shell;

/// <summary>
/// The speech bubble. It is a separate overlay, so it can always stay on the screen, even if the
/// character is at the edge. The window is always open. Without a notification it has no visible
/// part, so it can neither be seen nor clicked.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Windows are closed, not disposed; the closed event releases the field.")]
internal sealed partial class SpeechBubbleWindow : Window
{
    private const int EffectiveWidth = 270;
    private const int EffectiveHeight = 260;
    private const int EffectiveGap = 6;

    private readonly Func<ScreenArea> _getCharacterArea;
    private readonly OverlayRegion _region;

    /// <summary>Initializes a new instance of the <see cref="SpeechBubbleWindow"/> class.</summary>
    /// <param name="viewModel">The view model.</param>
    /// <param name="getCharacterArea">Returns the area of the character on the screen.</param>
    public SpeechBubbleWindow(SpeechBubbleViewModel viewModel, Func<ScreenArea> getCharacterArea)
    {
        ViewModel = viewModel;
        _getCharacterArea = getCharacterArea;

        InitializeComponent();

        // Bindings normally start when a window is activated. This window never is, because it
        // would take the keyboard away from the user.
        Bindings.Update();

        this.ConfigureAsOverlay(EffectiveWidth, EffectiveHeight);
        this.LimitToAreas([]);

        _region = new OverlayRegion(this, Root, [Bubble], Place);
        Closed += (_, _) => _region.Dispose();
        AppWindow.Show(activateWindow: false);
    }

    /// <summary>Gets the view model.</summary>
    public SpeechBubbleViewModel ViewModel { get; }

    /// <summary>Moves the bubble next to the character.</summary>
    public void Place()
    {
        if (_region?.Areas is not [RectInt32 bubble])
            return;

        ScreenArea character = _getCharacterArea();
        RectInt32 work = DisplayArea.GetFromPoint(
            new PointInt32(character.X + (character.Width / 2), character.Y + (character.Height / 2)),
            DisplayAreaFallback.Nearest).WorkArea;

        (int x, int y) = BubblePlacement.Calculate(
            new ScreenArea(work.X, work.Y, work.Width, work.Height),
            character,
            bubble.Width,
            bubble.Height,
            (int)(EffectiveGap * this.GetScale()));

        PointInt32 position = new(x - bubble.X, y - bubble.Y);
        if (AppWindow.Position != position)
        {
            AppWindow.Move(position);

            // Another monitor can have a different scaling.
            this.ResizeEffective(EffectiveWidth, EffectiveHeight);
        }
    }
}
