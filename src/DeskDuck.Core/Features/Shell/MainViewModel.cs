using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using DeskDuck.Core.Features.Movement;
using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Core.Features.Shell;

/// <summary>
/// View model of the overlay: the duck's picture, its position and the speech bubble.
/// It only uses framework-neutral types. Create it on the user interface thread: notifications
/// from background services are passed on to the thread that created it.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IRecipient<ShowNotificationMessage>, IDisposable
{
    private const string AssetFolder = "ms-appx:///Assets/Duck/";
    private const string SittingImage = AssetFolder + "duck-sitting.gif";

    private readonly IMessenger _messenger;
    private readonly IDuckWindowManager _windowManager;
    private readonly TimeProvider _timeProvider;
    private readonly SynchronizationContext? _uiContext = SynchronizationContext.Current;

    /// <summary>Ends the timer that hides the current notification.</summary>
    private CancellationTokenSource? _hideTimer;

    private ShowNotificationMessage? _current;

    /// <summary>
    /// Initializes a new instance of the <see cref="MainViewModel"/> class and starts receiving notifications.
    /// </summary>
    /// <param name="messenger">Delivers the notifications.</param>
    /// <param name="windowManager">Opens the other windows.</param>
    /// <param name="timeProvider">The clock used to hide notifications.</param>
    public MainViewModel(IMessenger messenger, IDuckWindowManager windowManager, TimeProvider timeProvider)
    {
        _messenger = messenger;
        _windowManager = windowManager;
        _timeProvider = timeProvider;
        _messenger.RegisterAll(this);
    }

    /// <summary>Gets or sets the address of the current duck picture.</summary>
    [ObservableProperty]
    public partial string DuckImageUri { get; set; } = SittingImage;

    /// <summary>Gets or sets the title of the notification.</summary>
    [ObservableProperty]
    public partial string NotificationTitle { get; set; } = string.Empty;

    /// <summary>Gets or sets the text of the notification.</summary>
    [ObservableProperty]
    public partial string NotificationText { get; set; } = string.Empty;

    /// <summary>Gets or sets the web address of the notification, if it has one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotificationLink))]
    public partial Uri? NotificationLink { get; set; }

    /// <summary>Gets or sets the title color as "#RRGGBB".</summary>
    [ObservableProperty]
    public partial string NotificationColorHex { get; set; } = GetColor(NotificationSeverity.None);

    /// <summary>Gets or sets a value indicating whether the speech bubble is visible.</summary>
    [ObservableProperty]
    public partial bool IsNotificationVisible { get; set; }

    /// <summary>Gets or sets the duck's position as text.</summary>
    [ObservableProperty]
    public partial string CoordinatesText { get; set; } = "X: 0, Y: 0";

    /// <summary>Gets or sets a value indicating whether the position is shown.</summary>
    [ObservableProperty]
    public partial bool AreCoordinatesVisible { get; set; } = true;

    /// <summary>Gets a value indicating whether the notification has a link.</summary>
    public bool HasNotificationLink => NotificationLink is not null;

    /// <summary>Shows the picture that matches the duck's state.</summary>
    /// <param name="state">The new state.</param>
    public void OnDuckStateChanged(DuckState state) => DuckImageUri = state switch
    {
        DuckState.WalkingLeft => AssetFolder + "duck-walking-to-left.gif",
        DuckState.WalkingRight => AssetFolder + "duck-walking-to-right.gif",
        DuckState.Held => AssetFolder + "pokeball.gif",
        _ => SittingImage,
    };

    /// <summary>Updates the position text.</summary>
    /// <param name="x">The new x position.</param>
    /// <param name="y">The new y position.</param>
    public void OnDuckPositionChanged(int x, int y) => CoordinatesText = $"X: {x}, Y: {y}";

    /// <inheritdoc/>
    public void Receive(ShowNotificationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (_uiContext is not null && SynchronizationContext.Current != _uiContext)
            _uiContext.Post(_ => Show(message), null);
        else
            Show(message);
    }

    /// <summary>Stops receiving notifications.</summary>
    public void Dispose()
    {
        _messenger.UnregisterAll(this);
        StopHideTimer();
    }

    private static string GetColor(NotificationSeverity severity) => severity switch
    {
        NotificationSeverity.Info => "#00008B",
        NotificationSeverity.Success => "#006400",
        NotificationSeverity.Warning or NotificationSeverity.Error => "#8B0000",
        _ => "#1A1A1A",
    };

    [RelayCommand]
    private void OpenChat() => _windowManager.OpenChatWindow();

    [RelayCommand]
    private void OpenSettings() => _windowManager.OpenSettingsWindow();

    [RelayCommand]
    private void Exit() => _windowManager.Shutdown();

    [RelayCommand]
    private void DismissNotification()
    {
        StopHideTimer();

        // Lets the consumer continue with the next message right away.
        _current?.Dismiss();
        HideNotification();
    }

    private void Show(ShowNotificationMessage message)
    {
        // The timer of the previous notification must not hide this one.
        StopHideTimer();

        _current = message;
        NotificationMessage notification = message.Notification;
        NotificationTitle = notification.DisplayTitle;
        NotificationText = notification.DisplayText;
        NotificationLink = notification.DisplayLink;
        NotificationColorHex = GetColor(notification.Severity);
        IsNotificationVisible = true;

        if (!message.IsPersistent)
        {
            _hideTimer = new CancellationTokenSource();
            _ = HideAfterDelayAsync(_hideTimer.Token);
        }
    }

    private async Task HideAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(NotificationDisplay.Duration, _timeProvider, cancellationToken);

            // A newer notification may have been shown after the timer ended but before this line ran.
            cancellationToken.ThrowIfCancellationRequested();
            HideNotification();
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer notification or dismissed.
        }
    }

    private void HideNotification()
    {
        _current = null;
        IsNotificationVisible = false;
        NotificationTitle = string.Empty;
        NotificationText = string.Empty;
        NotificationLink = null;
    }

    private void StopHideTimer()
    {
        _hideTimer?.Cancel();
        _hideTimer?.Dispose();
        _hideTimer = null;
    }
}
