using System.Diagnostics.CodeAnalysis;
using DeskDuck.Core.Features.Characters;
using DeskDuck.Core.Features.Focus;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Features.Shell;
using DeskDuck.Desktop.Common;
using DeskDuck.Platform;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;

namespace DeskDuck.Desktop.Features.Shell;

/// <summary>
/// The transparent overlay with the character. It moves itself to the positions calculated by
/// <see cref="IDuckMovementController"/> and takes the speech bubble along. This is also the main
/// window: the app ends when it is closed.
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Windows are closed, not disposed; OnClosed releases the fields.")]
public sealed partial class CharacterWindow : Window
{
    private const int EffectiveWidth = 120;

    // Room for the character with the remaining time above it and the coordinates below it.
    private const int EffectiveHeight = 100;

    private readonly IDuckMovementController _movement;
    private readonly ILogger<CharacterWindow> _logger;
    private readonly IDisposable? _optionsRegistration;
    private readonly OverlayRegion _region;
    private readonly WindowMessageHook _messageHook;
    private readonly ShellIntegration _integration;
    private readonly SpeechBubbleWindow _bubble;

    // Without this, the picture would be loaded again and flicker whenever the direction changes.
    private readonly Dictionary<Uri, BitmapImage> _pictures = [];

    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="CharacterWindow"/> class.</summary>
    /// <param name="viewModel">The view model.</param>
    /// <param name="bubbleViewModel">The view model of the speech bubble.</param>
    /// <param name="countdown">The remaining time of the focus timer.</param>
    /// <param name="movement">Calculates the positions.</param>
    /// <param name="shell">Opens the other windows.</param>
    /// <param name="menu">The menu.</param>
    /// <param name="integrationFactory">Creates the hotkeys and the icon in the notification area.</param>
    /// <param name="generalOptions">The general settings.</param>
    /// <param name="logger">The logger.</param>
    public CharacterWindow(
        CharacterViewModel viewModel,
        SpeechBubbleViewModel bubbleViewModel,
        FocusCountdownViewModel countdown,
        IDuckMovementController movement,
        AppShell shell,
        AppMenu menu,
        ShellIntegrationFactory integrationFactory,
        IOptionsMonitor<GeneralOptions> generalOptions,
        ILogger<CharacterWindow> logger)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(integrationFactory);
        ArgumentNullException.ThrowIfNull(generalOptions);

        ViewModel = viewModel;
        Countdown = countdown;
        _movement = movement;
        _logger = logger;

        InitializeComponent();
        if (!this.ConfigureAsOverlay(EffectiveWidth, EffectiveHeight))
            LogOverlayStyleFailed();

        _bubble = new SpeechBubbleWindow(bubbleViewModel, GetCharacterArea);
        _integration = integrationFactory.Create(this.GetHandle(), GetMenuPosition);
        _messageHook = new WindowMessageHook(this.GetHandle(), OnWindowMessage);

        Apply(generalOptions.CurrentValue);
        _optionsRegistration = generalOptions.OnChange(
            options => DispatcherQueue.TryEnqueue(() => Apply(options)));

        shell.Attach(this);
        _ = new CharacterPointerController(Picture, AppWindow, movement, menu, _bubble.Place, UpdateMovementArea);

        _movement.StateChanged += OnStateChanged;
        _movement.PositionChanged += OnPositionChanged;
        Closed += OnClosed;
        _region = new OverlayRegion(this, Root, [Picture, Coordinates, CountdownLabel], UpdateMovementArea);

        PointInt32 start = MoveToMainMonitor();
        _movement.Start(start.X, start.Y);
    }

    /// <summary>Gets the view model.</summary>
    public CharacterViewModel ViewModel { get; }

    /// <summary>Gets the remaining time of the focus timer.</summary>
    public FocusCountdownViewModel Countdown { get; }

    /// <summary>Gets the center of the character relative to the window, in physical pixels.</summary>
    internal PointInt32 CharacterCenter
    {
        get
        {
            RectInt32 picture = GetPictureArea();
            return new PointInt32(picture.X + (picture.Width / 2), picture.Y + (picture.Height / 2));
        }
    }

    /// <summary>Returns a picture. Each one is only loaded once.</summary>
    /// <param name="address">The address of the picture.</param>
    public BitmapImage? GetPicture(Uri? address)
    {
        if (address is null)
            return null;

        if (!_pictures.TryGetValue(address, out BitmapImage? picture))
        {
            picture = new BitmapImage(address);
            _pictures.Add(address, picture);
        }

        return picture;
    }

    /// <summary>Moves the character to the center of the main monitor.</summary>
    internal void BringBack()
    {
        PointInt32 center = MoveToMainMonitor();
        _movement.TeleportTo(center.X, center.Y);
    }

    private void Apply(GeneralOptions options)
    {
        ViewModel.AreCoordinatesVisible = options.ShowCoordinates;
        ViewModel.Select(options.Character);
    }

    /// <summary>
    /// Lets the character walk on its monitor, without covering the taskbar. Only its visible part
    /// has to stay inside. The transparent rest of the window may leave the screen.
    /// </summary>
    private void UpdateMovementArea()
    {
        this.ResizeEffective(EffectiveWidth, EffectiveHeight);

        SizeInt32 size = AppWindow.Size;
        RectInt32 work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        IReadOnlyList<RectInt32> visible = _region?.Areas is { Count: > 0 } areas
            ? areas
            : new RectInt32[] { new(0, 0, size.Width, size.Height) };

        int left = visible.Min(area => area.X);
        int top = visible.Min(area => area.Y);
        int right = size.Width - visible.Max(area => area.X + area.Width);
        int bottom = size.Height - visible.Max(area => area.Y + area.Height);

        _movement.SetArea(
            new ScreenArea(work.X - left, work.Y - top, work.Width + left + right, work.Height + top + bottom),
            size.Width,
            size.Height,
            this.GetScale());
        _bubble.Place();
    }

    /// <summary>Moves the overlay to the center of the main monitor and lets the character walk there.</summary>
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

    private RectInt32 GetPictureArea() => Picture.ActualWidth > 0 && Picture.XamlRoot is not null
        ? OverlayRegion.GetArea(Picture)
        : new RectInt32(0, 0, AppWindow.Size.Width, AppWindow.Size.Height);

    /// <summary>
    /// Returns everything that is visible: the character, and the remaining time and coordinates
    /// if they are shown. The speech bubble is placed next to it, so it covers none of them.
    /// </summary>
    private ScreenArea GetCharacterArea()
    {
        IReadOnlyList<RectInt32> visible =
            _region?.Areas is { Count: > 0 } areas ? areas : new RectInt32[] { GetPictureArea() };
        int left = visible.Min(area => area.X);
        int top = visible.Min(area => area.Y);
        int right = visible.Max(area => area.X + area.Width);
        int bottom = visible.Max(area => area.Y + area.Height);

        PointInt32 window = AppWindow.Position;
        return new ScreenArea(window.X + left, window.Y + top, right - left, bottom - top);
    }

    private PointInt32 GetMenuPosition()
    {
        PointInt32 center = CharacterCenter;
        return new PointInt32(AppWindow.Position.X + center.X, AppWindow.Position.Y + center.Y);
    }

    private bool OnWindowMessage(WindowMessage message)
    {
        // The resolution, the monitors, the scaling or the position of the taskbar have changed.
        if (message.Id is NativeMethods.DisplayChangeMessage
            or NativeMethods.DpiChangeMessage
            or NativeMethods.SettingChangeMessage)
        {
            DispatcherQueue.TryEnqueue(UpdateMovementArea);
        }

        // .NET keeps the time zone from the start. Without this, reminders and the quiet time
        // used the old one until the next start, for example after a journey.
        if (message.Id == NativeMethods.TimeChangeMessage)
            TimeZoneInfo.ClearCachedData();

        return _integration.Handle(message);
    }

    private void OnStateChanged(DuckState state) =>
        DispatcherQueue.TryEnqueue(() => ViewModel.OnStateChanged(state));

    private void OnPositionChanged(int x, int y) => DispatcherQueue.TryEnqueue(() =>
    {
        AppWindow.Move(new PointInt32(x, y));
        ViewModel.OnPositionChanged(x, y);
        _bubble.Place();
    });

    private void OnClosed(object sender, WindowEventArgs args)
    {
        // While the app ends, the host closes the window a second time. Previously everything was
        // released twice, and any step that cannot run twice would have stopped the exit.
        if (_isClosed)
            return;

        _isClosed = true;
        _region.Dispose();
        _movement.Stop();
        _movement.StateChanged -= OnStateChanged;
        _movement.PositionChanged -= OnPositionChanged;

        _optionsRegistration?.Dispose();
        _integration.Dispose();
        _messageHook.Dispose();
        _bubble.Close();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Windows rejected the overlay style")]
    private partial void LogOverlayStyleFailed();
}
