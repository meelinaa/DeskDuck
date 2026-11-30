using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskDuck.Core.Common;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>View model of the speech bubble. Create it on the user interface thread.</summary>
public sealed partial class SpeechBubbleViewModel : ObservableObject, IDisposable
{
    private readonly INotificationCenter _notifications;
    private readonly UiThread _uiThread = new();

    /// <summary>Initializes a new instance of the <see cref="SpeechBubbleViewModel"/> class.</summary>
    /// <param name="notifications">Decides what is visible.</param>
    public SpeechBubbleViewModel(INotificationCenter notifications)
    {
        ArgumentNullException.ThrowIfNull(notifications);

        _notifications = notifications;
        _notifications.Changed += OnChanged;
        Update();
    }

    /// <summary>Gets or sets a value indicating whether the speech bubble is visible.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; set; }

    /// <summary>Gets or sets the title.</summary>
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the text.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets the title color as "#RRGGBB".</summary>
    [ObservableProperty]
    public partial string ColorHex { get; set; } = SeverityColors.Get(NotificationSeverity.None);

    /// <summary>Gets or sets the web address, if there is one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLink), nameof(LinkText))]
    public partial Uri? Link { get; set; }

    /// <summary>Gets or sets how many notifications are waiting in the app.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CloseAllText))]
    public partial int WaitingCount { get; set; }

    /// <summary>Gets a value indicating whether there is a link.</summary>
    public bool HasLink => Link is not null;

    /// <summary>
    /// Gets the text of the link. It names the website, so nobody has to open a link without
    /// knowing where it leads. Unusual letters are shown in their technical form, because some of
    /// them look like the letters of a known address.
    /// </summary>
    public string LinkText => Link is null ? string.Empty : Strings.OpenWebsite(Link.IdnHost);

    /// <summary>Gets the text of the button that closes all notifications.</summary>
    public string CloseAllText => WaitingCount > 0 ? Strings.CloseAllCount(WaitingCount + 1) : Strings.CloseAll;

    /// <summary>Stops listening for changes.</summary>
    public void Dispose() => _notifications.Changed -= OnChanged;

    [RelayCommand]
    private void Dismiss() => _notifications.Dismiss();

    [RelayCommand]
    private void DismissAll() => _notifications.DismissAll();

    private void OnChanged() => _uiThread.Run(Update);

    private void Update()
    {
        (NotificationMessage? current, int waiting) = _notifications.Snapshot;
        if (current is not null)
        {
            Title = current.DisplayTitle;
            Text = current.DisplayText;
            Link = current.DisplayLink;
            ColorHex = SeverityColors.Get(current.Severity);
        }

        WaitingCount = waiting;
        IsVisible = current is not null;
    }
}

/// <summary>The title colors of notifications. They are readable on a white background.</summary>
public static class SeverityColors
{
    /// <summary>Returns the color for a severity as "#RRGGBB".</summary>
    /// <param name="severity">The severity.</param>
    public static string Get(NotificationSeverity severity) => severity switch
    {
        NotificationSeverity.Info => "#00008B",
        NotificationSeverity.Success => "#006400",
        NotificationSeverity.Warning or NotificationSeverity.Error => "#8B0000",
        _ => "#1A1A1A",
    };
}
