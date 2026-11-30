using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Desktop.Platform;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using Windows.UI;

namespace DeskDuck.Desktop.Features.Shell;

/// <summary>
/// The transparent overlay with the duck and its speech bubble. It moves itself to the positions
/// calculated by <see cref="IDuckMovementController"/>.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Windows are closed, not disposed; OnClosed releases the fields.")]
public sealed partial class MainWindow : Window
{
    private const int EffectiveSize = 300;

    private readonly IDuckMovementController _movement;
    private readonly ILogger<MainWindow> _logger;
    private readonly IDisposable? _optionsRegistration;
    private readonly WindowMessageHook _messageHook;
    private readonly GlobalHotkey? _hotkey;
    private RectInt32[] _visibleAreas = [];

    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class.</summary>
    /// <param name="viewModel">The view model.</param>
    /// <param name="movement">Calculates the duck's positions.</param>
    /// <param name="windowManager">Opens the other windows.</param>
    /// <param name="generalOptions">The general settings.</param>
    /// <param name="logger">The logger.</param>
    public MainWindow(
        MainViewModel viewModel,
        IDuckMovementController movement,
        DuckWindowManager windowManager,
        IOptionsMonitor<GeneralOptions> generalOptions,
        ILogger<MainWindow> logger)
    {
        ArgumentNullException.ThrowIfNull(windowManager);
        ArgumentNullException.ThrowIfNull(generalOptions);

        ViewModel = viewModel;
        _movement = movement;
        _logger = logger;

        InitializeComponent();
        ConfigureOverlay();

        _messageHook = new WindowMessageHook(this.GetHandle(), OnWindowMessage);
        _hotkey = TryRegisterHotkey();

        ViewModel.AreCoordinatesVisible = generalOptions.CurrentValue.ShowCoordinates;
        _optionsRegistration = generalOptions.OnChange(options => DispatcherQueue.TryEnqueue(
            () => ViewModel.AreCoordinatesVisible = options.ShowCoordinates));

        windowManager.Attach(this);
        _ = new DuckPointerController(DuckImage, AppWindow, movement, UpdateMovementArea);

        _movement.StateChanged += OnDuckStateChanged;
        _movement.PositionChanged += OnDuckPositionChanged;
        Closed += OnClosed;
        Root.LayoutUpdated += OnLayoutUpdated;

        PointInt32 start = MoveToMainMonitor();
        _movement.Start(start.X, start.Y);
    }

    /// <summary>Gets the view model.</summary>
    public MainViewModel ViewModel { get; }

    /// <summary>Converts a color such as "#8B0000" to a brush. Invalid colors become black.</summary>
    /// <param name="hex">The color.</param>
    public static SolidColorBrush ToBrush(string hex)
    {
        ReadOnlySpan<char> digits = hex.AsSpan().TrimStart('#');

        if (digits.Length != 6
            || !int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
        {
            return new SolidColorBrush(Colors.Black);
        }

        return new SolidColorBrush(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    private void ConfigureOverlay()
    {
        SystemBackdrop = new TransparentBackdrop();

        OverlappedPresenter presenter = OverlappedPresenter.CreateForToolWindow();
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(false, false);
        AppWindow.SetPresenter(presenter);

        this.ResizeEffective(EffectiveSize, EffectiveSize);

        if (!this.ApplyOverlayStyle())
            LogOverlayStyleFailed();
    }

    private GlobalHotkey? TryRegisterHotkey()
    {
        try
        {
            return new GlobalHotkey(this.GetHandle());
        }
        catch (Win32Exception ex)
        {
            // The duck works without the hotkey, so this is not a reason to stop.
            LogHotkeyUnavailable(ex);
            return null;
        }
    }

    /// <summary>
    /// Lets the duck walk on the monitor it is on, without covering the taskbar. The size is
    /// updated as well, because the new monitor can have a different scaling.
    /// </summary>
    private void UpdateMovementArea()
    {
        this.ResizeEffective(EffectiveSize, EffectiveSize);

        RectInt32 area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        _movement.SetArea(
            new ScreenArea(area.X, area.Y, area.Width, area.Height),
            AppWindow.Size.Width,
            AppWindow.Size.Height);
    }

    /// <summary>Moves the overlay to the center of the main monitor and lets the duck walk there.</summary>
    /// <returns>The new position.</returns>
    private PointInt32 MoveToMainMonitor()
    {
        // The overlay has to be there first, because its size and the movement area depend on its
        // monitor. If the size changes, so does the center.
        AppWindow.Move(GetCenter(DisplayArea.Primary));
        UpdateMovementArea();

        PointInt32 center = GetCenter(DisplayArea.Primary);
        AppWindow.Move(center);
        return center;
    }

    private PointInt32 GetCenter(DisplayArea display)
    {
        RectInt32 area = display.WorkArea;
        return new PointInt32(
            area.X + ((area.Width - AppWindow.Size.Width) / 2),
            area.Y + ((area.Height - AppWindow.Size.Height) / 2));
    }

    private bool OnWindowMessage(uint message, nint wParam)
    {
        if (GlobalHotkey.IsPressed(message, wParam))
        {
            DispatcherQueue.TryEnqueue(BringBackDuck);
            return true;
        }

        // The resolution changed, or a monitor was added or removed.
        if (message == NativeMethods.DisplayChangeMessage)
            DispatcherQueue.TryEnqueue(UpdateMovementArea);

        return false;
    }

    private void BringBackDuck()
    {
        PointInt32 center = MoveToMainMonitor();
        _movement.TeleportTo(center.X, center.Y);
    }

    private void OnDuckStateChanged(DuckState state) =>
        DispatcherQueue.TryEnqueue(() => ViewModel.OnDuckStateChanged(state));

    private void OnDuckPositionChanged(int x, int y) => DispatcherQueue.TryEnqueue(() =>
    {
        AppWindow.Move(new PointInt32(x, y));
        ViewModel.OnDuckPositionChanged(x, y);
    });

    /// <summary>
    /// Keeps the empty part of the overlay from blocking clicks. This event is raised very often,
    /// so the window is only changed when an area has really moved.
    /// </summary>
    [SuppressMessage(
        "Major Code Smell",
        "S1172:Unused method parameters should be removed",
        Justification = "The event requires both. VS Code and dotnet format do not recognize this after a build.")]
    private void OnLayoutUpdated(object? sender, object e)
    {
        RectInt32[] areas =
        [
            .. new FrameworkElement[] { SpeechBubble, DuckImage, Coordinates }
                .Where(element => element.Visibility == Visibility.Visible && element.ActualWidth > 0)
                .Select(GetPhysicalArea),
        ];

        if (areas.AsSpan().SequenceEqual(_visibleAreas))
            return;

        _visibleAreas = areas;
        this.LimitToAreas(areas);
    }

    private static RectInt32 GetPhysicalArea(FrameworkElement element)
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

    private void OnClosed(object sender, WindowEventArgs args)
    {
        Root.LayoutUpdated -= OnLayoutUpdated;
        _movement.Stop();
        _movement.StateChanged -= OnDuckStateChanged;
        _movement.PositionChanged -= OnDuckPositionChanged;

        _optionsRegistration?.Dispose();
        _hotkey?.Dispose();
        _messageHook.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The hotkey Ctrl+Alt+Shift+D is not available")]
    private partial void LogHotkeyUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Windows rejected the overlay style")]
    private partial void LogOverlayStyleFailed();
}
