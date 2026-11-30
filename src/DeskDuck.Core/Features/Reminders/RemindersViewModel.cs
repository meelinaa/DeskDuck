using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskDuck.Core.Common;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Reminders;

/// <summary>View model of the reminders. Create it on the user interface thread.</summary>
public sealed partial class RemindersViewModel : ObservableObject, IDisposable
{
    private readonly IReminders _reminders;
    private readonly TimeProvider _timeProvider;
    private readonly UiThread _uiThread = new();

    /// <summary>Initializes a new instance of the <see cref="RemindersViewModel"/> class.</summary>
    /// <param name="reminders">Manages the reminders.</param>
    /// <param name="timeProvider">The clock.</param>
    public RemindersViewModel(IReminders reminders, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(reminders);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _reminders = reminders;
        _timeProvider = timeProvider;
        Time = timeProvider.GetLocalNow().AddHours(1).TimeOfDay;
        _reminders.Changed += OnChanged;
        Update();
    }

    /// <summary>Gets the reminders. The next one is the first.</summary>
    public ObservableCollection<ReminderItem> Items { get; } = [];

    /// <summary>Gets the choices for repeating, in the order of <see cref="ReminderRepeat"/>.</summary>
    public IReadOnlyList<string> RepeatChoices { get; } =
        [Strings.RepeatOnce, Strings.RepeatDaily, Strings.RepeatWeekdays, Strings.RepeatWeekly];

    /// <summary>Gets or sets the text of the new reminder.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the new reminder is due at <see cref="Time"/>.
    /// Otherwise it is due in <see cref="Minutes"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInMinutes))]
    public partial bool IsAtTime { get; set; }

    /// <summary>Gets or sets the minutes until the new reminder is due.</summary>
    [ObservableProperty]
    public partial double Minutes { get; set; } = 10;

    /// <summary>Gets or sets the time of day of the new reminder.</summary>
    [ObservableProperty]
    public partial TimeSpan Time { get; set; }

    /// <summary>Gets or sets the index of the selected repeat choice.</summary>
    [ObservableProperty]
    public partial int RepeatIndex { get; set; }

    /// <summary>Gets or sets a value indicating whether there are no reminders.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    /// <summary>Gets a value indicating whether the new reminder is due in some minutes.</summary>
    public bool IsInMinutes => !IsAtTime;

    /// <summary>Stops listening for changes.</summary>
    public void Dispose() => _reminders.Changed -= OnChanged;

    private static string Describe(Reminder reminder) => reminder.Repeat switch
    {
        ReminderRepeat.Daily => Strings.DueRepeated(reminder.DueAt, Strings.RepeatDaily),
        ReminderRepeat.Weekdays => Strings.DueRepeated(reminder.DueAt, Strings.RepeatWeekdays),
        ReminderRepeat.Weekly => Strings.DueRepeated(reminder.DueAt, Strings.RepeatWeekly),
        _ => Strings.DueOnce(reminder.DueAt),
    };

    private bool CanAdd() => !string.IsNullOrWhiteSpace(Text);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        DateTimeOffset now = _timeProvider.GetLocalNow();
        ReminderRepeat repeat = (ReminderRepeat)Math.Max(0, RepeatIndex);
        double minutes = double.IsNaN(Minutes) ? 10 : Math.Clamp(Math.Round(Minutes), 1, 60 * 24 * 7);

        DateTimeOffset dueAt = IsAtTime
            ? Reminder.GetFirstTime(TimeOnly.FromTimeSpan(Time), repeat, now, _timeProvider.LocalTimeZone)
            : now.AddMinutes(minutes);

        _reminders.Add(Text.Trim(), dueAt, repeat);
        Text = string.Empty;
    }

    [RelayCommand]
    private void Remove(Guid id) => _reminders.Remove(id);

    private void OnChanged() => _uiThread.Run(Update);

    private void Update()
    {
        Items.Clear();
        foreach (Reminder reminder in _reminders.Items)
            Items.Add(new ReminderItem(reminder.Text, Describe(reminder), Strings.DeleteItem(reminder.Text), reminder.Id, RemoveCommand));

        IsEmpty = Items.Count == 0;
    }
}

/// <summary>A reminder as it is shown in the list.</summary>
/// <param name="Text">The text of the reminder.</param>
/// <param name="Details">When it is due.</param>
/// <param name="DeleteText">The description of the delete button for screen readers.</param>
/// <param name="Id">The reminder.</param>
/// <param name="RemoveCommand">Removes the reminder.</param>
public sealed record ReminderItem(
    string Text,
    string Details,
    string DeleteText,
    Guid Id,
    IRelayCommand<Guid> RemoveCommand);
