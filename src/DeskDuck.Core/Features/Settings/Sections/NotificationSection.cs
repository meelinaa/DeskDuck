using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Settings.Sections;

/// <summary>Display time, sender rules and the automatic "do not disturb".</summary>
public sealed partial class NotificationSection : SettingsSection
{
    // The rules when the window was opened. Saving only applies the differences to them.
    private SenderRule[] _loadedRules = [];

    /// <summary>Gets the rules.</summary>
    public ObservableCollection<SenderRuleItem> Rules { get; } = [];

    /// <summary>Gets or sets the general display time in seconds.</summary>
    [ObservableProperty]
    public partial double DisplaySeconds { get; set; }

    /// <summary>Gets or sets the sender for a new rule.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRuleCommand))]
    public partial string NewSource { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether it turns on for full-screen applications.</summary>
    [ObservableProperty]
    public partial bool DuringFullScreen { get; set; }

    /// <summary>Gets or sets a value indicating whether there is a daily quiet time.</summary>
    [ObservableProperty]
    public partial bool ScheduleEnabled { get; set; }

    /// <summary>Gets or sets when the quiet time starts.</summary>
    [ObservableProperty]
    public partial TimeSpan ScheduleStart { get; set; }

    /// <summary>Gets or sets when the quiet time ends.</summary>
    [ObservableProperty]
    public partial TimeSpan ScheduleEnd { get; set; }

    /// <inheritdoc/>
    internal override void Load(UserSettings settings)
    {
        DisplaySeconds = settings.Notifications.DisplaySeconds;

        _loadedRules = [.. settings.Notifications.Rules];
        Rules.Clear();
        foreach (SenderRule rule in settings.Notifications.Rules)
            Rules.Add(new SenderRuleItem(rule, RemoveRuleCommand));

        DoNotDisturbOptions doNotDisturb = settings.DoNotDisturb;
        DuringFullScreen = doNotDisturb.DuringFullScreen;
        ScheduleEnabled = doNotDisturb.ScheduleEnabled;
        ScheduleStart = doNotDisturb.ScheduleStart.ToTimeSpan();
        ScheduleEnd = doNotDisturb.ScheduleEnd.ToTimeSpan();
    }

    /// <inheritdoc/>
    internal override UserSettings Apply(UserSettings settings) => settings with
    {
        Notifications = new NotificationOptions
        {
            DisplaySeconds = ToWholeNumber(
                DisplaySeconds,
                NotificationOptions.MinDisplaySeconds,
                NotificationOptions.MaxDisplaySeconds,
                settings.Notifications.DisplaySeconds),
            Rules = MergeRules(settings.Notifications.Rules),
        },
        DoNotDisturb = new DoNotDisturbOptions
        {
            DuringFullScreen = DuringFullScreen,
            ScheduleEnabled = ScheduleEnabled,
            ScheduleStart = TimeOnly.FromTimeSpan(ScheduleStart),
            ScheduleEnd = TimeOnly.FromTimeSpan(ScheduleEnd),
        },
    };

    /// <inheritdoc/>
    internal override string? GetError() =>
        ScheduleEnabled && ScheduleStart == ScheduleEnd ? Strings.ErrorQuietTime : null;

    private static bool IsSameSender(SenderRule first, SenderRule second) =>
        first.Source.Trim().Equals(second.Source.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Applies only what was changed in this window to the stored rules. The notification window
    /// can add a rule while this window is open. Previously saving here removed it again.
    /// </summary>
    private SenderRule[] MergeRules(IReadOnlyList<SenderRule> stored)
    {
        SenderRule[] current = [.. Rules.Select(rule => rule.ToRule())];
        List<SenderRule> merged = [.. stored];

        foreach (SenderRule removed in _loadedRules.Where(rule => !current.Any(other => IsSameSender(other, rule))))
            merged.RemoveAll(rule => IsSameSender(rule, removed));

        // A changed rule keeps its place, a new one comes last.
        foreach (SenderRule changed in current.Where(rule => !_loadedRules.Contains(rule)))
        {
            int index = merged.FindIndex(rule => IsSameSender(rule, changed));
            if (index >= 0)
                merged[index] = changed;
            else
                merged.Add(changed);
        }

        return [.. merged];
    }

    private bool CanAddRule() => !string.IsNullOrWhiteSpace(NewSource)
        && !Rules.Any(rule => rule.Source.Equals(NewSource.Trim(), StringComparison.OrdinalIgnoreCase));

    [RelayCommand(CanExecute = nameof(CanAddRule))]
    private void AddRule()
    {
        Rules.Add(new SenderRuleItem(
            new SenderRule { Source = NewSource.Trim(), Mode = SenderMode.Important }, RemoveRuleCommand));
        NewSource = string.Empty;
    }

    [RelayCommand]
    private void RemoveRule(SenderRuleItem rule)
    {
        Rules.Remove(rule);
        AddRuleCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>A sender rule that can be edited.</summary>
public sealed partial class SenderRuleItem : ObservableObject
{
    /// <summary>Initializes a new instance of the <see cref="SenderRuleItem"/> class.</summary>
    /// <param name="rule">The stored rule.</param>
    /// <param name="removeCommand">Removes the rule from the list.</param>
    public SenderRuleItem(SenderRule rule, IRelayCommand<SenderRuleItem> removeCommand)
    {
        ArgumentNullException.ThrowIfNull(rule);

        Source = rule.Source;
        RemoveCommand = removeCommand;
        ModeIndex = (int)rule.Mode;
        DisplaySeconds = rule.DisplaySeconds ?? double.NaN;
    }

    /// <summary>Gets the sender.</summary>
    public string Source { get; }

    /// <summary>Gets the command that removes the rule.</summary>
    public IRelayCommand<SenderRuleItem> RemoveCommand { get; }

    /// <summary>Gets the choices, in the order of <see cref="SenderMode"/>.</summary>
    public IReadOnlyList<string> Modes { get; } = [Strings.ModeNormal, Strings.ModeImportant, Strings.ModeMuted];

    /// <summary>Gets the description of the delete button for screen readers.</summary>
    public string DeleteText => Strings.DeleteItem(Source);

    /// <summary>Gets the description of the display time.</summary>
    public string SecondsText { get; } = Strings.DisplaySeconds;

    /// <summary>Gets the text for an empty display time.</summary>
    public string StandardText { get; } = Strings.Standard;

    /// <summary>Gets or sets the index of the selected choice.</summary>
    [ObservableProperty]
    public partial int ModeIndex { get; set; }

    /// <summary>Gets or sets the display time. An empty box (NaN) stands for the general one.</summary>
    [ObservableProperty]
    public partial double DisplaySeconds { get; set; }

    /// <summary>Returns the edited rule.</summary>
    internal SenderRule ToRule() => new()
    {
        Source = Source,
        Mode = (SenderMode)Math.Max(0, ModeIndex),
        DisplaySeconds = double.IsNaN(DisplaySeconds)
            ? null
            : (int)Math.Clamp(
                Math.Round(DisplaySeconds),
                NotificationOptions.MinDisplaySeconds,
                NotificationOptions.MaxDisplaySeconds),
    };
}
