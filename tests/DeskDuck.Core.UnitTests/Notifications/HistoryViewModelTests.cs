using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Settings;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class HistoryViewModelTests : IDisposable
{
    private readonly FakeTimeProvider _time = TestTime.CreateClock("2026-11-30 09:00");
    private readonly FakeNotificationCenter _notifications = new();
    private readonly FakeSettingsRepository _settings = new();
    private readonly ListLogger<HistoryViewModel> _logger = new();
    private readonly NotificationHistory _history;
    private readonly HistoryViewModel _viewModel;

    public HistoryViewModelTests()
    {
        _history = new NotificationHistory(new MemoryStore<NotificationHistoryDocument>(), _time);
        _viewModel = new HistoryViewModel(
            _history, _notifications, new FakeDoNotDisturb(), _settings, _time, _logger);
    }

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public void EmptyHistory_CannotBeCleared()
    {
        Assert.True(_viewModel.IsEmpty);
        Assert.False(_viewModel.ClearCommand.CanExecute(null));
    }

    [Fact]
    public void NewNotifications_AppearWithTheLocalTimeAndTheReason()
    {
        _history.Add(
            new NotificationMessage { Source = " CI ", Title = "Build", Text = "Done", Link = "https://example.com" },
            NotificationOutcome.Shown);
        _history.Add(new NotificationMessage { Text = "Missed" }, NotificationOutcome.Missed);
        _history.Add(new NotificationMessage { Text = "Muted" }, NotificationOutcome.Muted);

        Assert.False(_viewModel.IsEmpty);
        Assert.Equal(
            ["30.11.2026 09:00 · stummgeschaltet", "30.11.2026 09:00 · nicht angezeigt", "30.11.2026 09:00"],
            _viewModel.Items.Select(item => item.Details));

        HistoryItem build = _viewModel.Items[2];
        Assert.Equal(("Build", "Done", "CI"), (build.Title, build.Text, build.Source));
        Assert.Equal("example.com öffnen", build.LinkText);
        Assert.True(build.HasSource && build.HasLink);
        Assert.Contains("CI", build.RuleText, StringComparison.Ordinal);

        HistoryItem missed = _viewModel.Items[1];
        Assert.False(missed.HasSource || missed.HasLink);
        Assert.Empty(missed.LinkText);
    }

    [Fact]
    public void Clear_EmptiesTheList()
    {
        _history.Add(new NotificationMessage { Text = "One" }, NotificationOutcome.Shown);

        _viewModel.ClearCommand.Execute(null);

        Assert.Empty(_viewModel.Items);
        Assert.True(_viewModel.IsEmpty);
    }

    [Fact]
    public void DismissAll_ClosesAllNotifications()
    {
        _viewModel.DismissAllCommand.Execute(null);

        Assert.Equal(1, _notifications.DismissAllCount);
    }

    [Fact]
    public void SetRule_ChangesOnlyTheRuleOfThisSender()
    {
        _settings.Stored = new UserSettings
        {
            Notifications = new NotificationOptions
            {
                DisplaySeconds = 12,
                Rules =
                [
                    new SenderRule { Source = "CI", Mode = SenderMode.Muted, DisplaySeconds = 60 },
                    new SenderRule { Source = "Other" },
                ],
            },
        };

        _viewModel.SetRule("ci", SenderMode.Important);
        _viewModel.SetRule(" New ", SenderMode.Muted);

        NotificationOptions saved = _settings.Stored.Notifications;
        Assert.Equal(12, saved.DisplaySeconds);
        Assert.Equal(
            [
                new SenderRule { Source = "Other" },
                new SenderRule { Source = "CI", Mode = SenderMode.Important, DisplaySeconds = 60 },
                new SenderRule { Source = "New", Mode = SenderMode.Muted },
            ],
            saved.Rules);
    }

    [Fact]
    public void SetRule_ExplainsTheResult()
    {
        Assert.False(_viewModel.HasInfo);

        HashSet<string> texts = [];
        foreach (SenderMode mode in Enum.GetValues<SenderMode>())
        {
            _viewModel.SetRule("CI", mode);
            Assert.Contains("CI", _viewModel.InfoText, StringComparison.Ordinal);
            texts.Add(_viewModel.InfoText);
        }

        Assert.Equal(3, texts.Count);
        Assert.True(_viewModel.HasInfo);
    }

    [Fact]
    public void SetRule_ReportsAnError()
    {
        _settings.Error = new SettingsException("broken file");

        _viewModel.SetRule("CI", SenderMode.Muted);

        Assert.Contains("broken file", _viewModel.InfoText, StringComparison.Ordinal);
        Assert.True(_viewModel.HasFailed);
        Assert.Equal(1, _logger.Count(LogLevel.Error));

        _settings.Error = null;
        _viewModel.SetRule("CI", SenderMode.Muted);
        Assert.False(_viewModel.HasFailed);
    }

    [Fact]
    public void AfterDispose_ChangesAreIgnored()
    {
        _viewModel.Dispose();

        _history.Add(new NotificationMessage { Text = "Too late" }, NotificationOutcome.Shown);

        Assert.Empty(_viewModel.Items);
    }
}
