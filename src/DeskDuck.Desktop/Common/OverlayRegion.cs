using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.Graphics;

namespace DeskDuck.Desktop.Common;

/// <summary>
/// Keeps the empty part of an overlay from blocking clicks. The window is reduced to its visible
/// elements. If nothing is visible, the window cannot be seen or clicked at all.
/// </summary>
internal sealed class OverlayRegion : IDisposable
{
    private readonly Window _window;
    private readonly FrameworkElement _root;
    private readonly FrameworkElement[] _elements;
    private readonly Action _onChanged;

    /// <summary>Initializes a new instance of the <see cref="OverlayRegion"/> class.</summary>
    /// <param name="window">The overlay.</param>
    /// <param name="root">The content of the window.</param>
    /// <param name="elements">The elements that can be visible.</param>
    /// <param name="onChanged">Called when a visible element has moved or changed its size.</param>
    public OverlayRegion(Window window, FrameworkElement root, FrameworkElement[] elements, Action onChanged)
    {
        _window = window;
        _root = root;
        _elements = elements;
        _onChanged = onChanged;
        _root.LayoutUpdated += OnLayoutUpdated;
    }

    /// <summary>Gets the visible areas in physical pixels, relative to the window content.</summary>
    public IReadOnlyList<RectInt32> Areas { get; private set; } = [];

    /// <summary>Returns the area of an element in physical pixels, relative to the window content.</summary>
    /// <param name="element">The element.</param>
    public static RectInt32 GetArea(FrameworkElement element)
    {
        Rect area = element.TransformToVisual(null)
            .TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        double scale = element.XamlRoot.RasterizationScale;

        // Rounded outwards, so no edge is cut off.
        int left = (int)Math.Floor(area.Left * scale);
        int top = (int)Math.Floor(area.Top * scale);
        return new RectInt32(
            left,
            top,
            (int)Math.Ceiling(area.Right * scale) - left,
            (int)Math.Ceiling(area.Bottom * scale) - top);
    }

    /// <summary>Stops watching the elements.</summary>
    public void Dispose() => _root.LayoutUpdated -= OnLayoutUpdated;

    /// <summary>
    /// This event is raised very often, so the window is only changed when an area has really moved.
    /// </summary>
    [SuppressMessage(
        "Major Code Smell",
        "S1172:Unused method parameters should be removed",
        Justification = "The event requires both. VS Code and dotnet format do not recognize this after a build.")]
    private void OnLayoutUpdated(object? sender, object e)
    {
        RectInt32[] areas =
        [
            .. _elements
                .Where(element => element.Visibility == Visibility.Visible && element.ActualWidth > 0)
                .Select(GetArea),
        ];

        if (areas.SequenceEqual(Areas) && areas.Length > 0)
            return;

        bool hasChanged = !areas.SequenceEqual(Areas);
        Areas = areas;
        _window.LimitToAreas(areas);

        if (hasChanged)
            _onChanged();
    }
}
