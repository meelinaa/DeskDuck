using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskDuck.Core.Common;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Settings;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// View model of the notification window: the history, sender rules and "do not disturb". Create
/// it on the user interface thread.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject, IDisposable
{
    private readonly NotificationHistory _history;
    private readonly INotificationCenter _notifications;
    private readonly ISettingsRepository _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HistoryViewModel> _logger;
    private readonly UiThread _uiThread = new();

    /// <summary>Initializes a new instance of the <see cref="HistoryViewModel"/> class.</summary>
    /// <param name="history">The notifications to show.</param>
    /// <param name="notifications">Closes all notifications.</param>
    /// <param name="doNotDisturb">The "do not disturb" service.</param>
    /// <param name="settings">Stores sender rules.</param>
    /// <param name="timeProvider">Knows the local time zone.</param>
    /// <param name="logger">The logger.</param>
    public HistoryViewModel(
        NotificationHistory history,
        INotificationCenter notifications,
        IDoNotDisturb doNotDisturb,
        ISettingsRepository settings,
        TimeProvider timeProvider,
        ILogger<HistoryViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(history);

        _history = history;
        _notifications = notifications;
        _settings = settings;
        _timeProvider = timeProvider;
        _logger = logger;
        DoNotDisturb = new DoNotDisturbViewModel(doNotDisturb);

        _history.Changed += OnChanged;
        Update();
    }

    /// <summary>Gets the "do not disturb" controls.</summary>
    public DoNotDisturbViewModel DoNotDisturb { get; }

    /// <summary>Gets the notifications. The newest one is the first.</summary>
    public ObservableCollection<HistoryItem> Items { get; } = [];

    /// <summary>Gets or sets a value indicating whether there are no notifications.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    public partial bool IsEmpty { get; set; }

    /// <summary>Gets or sets the result of the last change of a rule, or an empty text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInfo))]
    public partial string InfoText { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the last change of a rule failed.</summary>
    [ObservableProperty]
    public partial bool HasFailed { get; set; }

    /// <summary>Gets a value indicating whether there is a result to show.</summary>
    public bool HasInfo => InfoText.Length > 0;

    /// <summary>Changes how the notifications of a sender are treated.</summary>
    /// <param name="source">The sender.</param>
    /// <param name="mode">The new mode.</param>
    public void SetRule(string source, SenderMode mode)
    {
        try
        {
            UserSettings stored = _settings.Load();
            SenderRule rule = stored.Notifications.FindRule(source) ?? new SenderRule { Source = source.Trim() };
            SenderRule changed = rule with { Mode = mode };

            _settings.Save(stored with
            {
                Notifications = stored.Notifications with
                {
                    Rules = [.. stored.Notifications.Rules.Where(other => other != rule), changed],
                },
            });

            HasFailed = false;
            InfoText = mode switch
            {
                SenderMode.Important => Strings.RuleImportant(source),
                SenderMode.Muted => Strings.RuleMuted(source),
                _ => Strings.RuleNormal(source),
            };
        }
        catch (SettingsException ex)
        {
            LogRuleFailed(ex);
            HasFailed = true;
            InfoText = Strings.SaveFailed(ex.Message);
        }
    }

    /// <summary>Stops listening for changes.</summary>
    public void Dispose()
    {
        _history.Changed -= OnChanged;
        DoNotDisturb.Dispose();
    }

    private bool CanClear() => !IsEmpty;

    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear() => _history.Clear();

    [RelayCommand]
    private void DismissAll() => _notifications.DismissAll();

    private void OnChanged() => _uiThread.Run(Update);

    private void Update()
    {
        Items.Clear();
        foreach (NotificationRecord record in _history.Records)
            Items.Add(new HistoryItem(record, _timeProvider.LocalTimeZone));

        IsEmpty = Items.Count == 0;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The sender rule could not be saved")]
    private partial void LogRuleFailed(Exception exception);
}

/// <summary>A notification as it is shown in the history.</summary>
/// <param name="record">The notification.</param>
/// <param name="timeZone">The local time zone.</param>
public sealed class HistoryItem(NotificationRecord record, TimeZoneInfo timeZone)
{
    /// <summary>Gets the title.</summary>
    public string Title { get; } = record.Message.DisplayTitle;

    /// <summary>Gets the text.</summary>
    public string Text { get; } = record.Message.DisplayText;

    /// <summary>Gets the sender, or an empty text when it is unknown.</summary>
    public string Source { get; } = record.Message.Source?.Trim() ?? string.Empty;

    /// <summary>Gets the local time, and the reason when it was not shown.</summary>
    public string Details { get; } = Describe(record, TimeZoneInfo.ConvertTime(record.Time, timeZone));

    /// <summary>Gets the web address, if there is one.</summary>
    public Uri? Link { get; } = record.Message.DisplayLink;

    /// <summary>Gets the text of the link.</summary>
    public string LinkText => Link is null ? string.Empty : Strings.OpenWebsite(Link.IdnHost);

    /// <summary>Gets a value indicating whether there is a link.</summary>
    public bool HasLink => Link is not null;

    /// <summary>Gets a value indicating whether there can be a rule for the sender.</summary>
    public bool HasSource => Source.Length > 0;

    /// <summary>Gets the description of the rule button for screen readers.</summary>
    public string RuleText => Strings.RuleFor(Source);

    private static string Describe(NotificationRecord record, DateTimeOffset time) => record.Outcome switch
    {
        NotificationOutcome.Missed => Strings.HistoryMissed(time),
        NotificationOutcome.Muted => Strings.HistoryMuted(time),
        _ => Strings.HistoryShown(time),
    };
}
