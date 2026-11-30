using DeskDuck.Core.Features.Reminders;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace DeskDuck.Core.UnitTests.Reminders;

public sealed class RemindersViewModelTests : IDisposable
{
    private readonly FakeTimeProvider _time = TestTime.CreateClock("2026-11-30 09:00");
    private readonly ReminderService _service;
    private readonly RemindersViewModel _viewModel;

    public RemindersViewModelTests()
    {
        _service = new ReminderService(
            new MemoryStore<ReminderDocument>(), new FakeNotificationCenter(), _time);
        _viewModel = new RemindersViewModel(_service, _time);
    }

    public void Dispose()
    {
        _viewModel.Dispose();
        _service.Dispose();
    }

    [Fact]
    public void NewReminder_SuggestsATimeInOneHour()
    {
        Assert.Equal(new TimeSpan(10, 0, 0), _viewModel.Time);
        Assert.True(_viewModel.IsInMinutes);
        Assert.True(_viewModel.IsEmpty);
        Assert.Equal(Enum.GetValues<ReminderRepeat>().Length, _viewModel.RepeatChoices.Distinct().Count());
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void WithoutAText_NothingCanBeAdded(string text)
    {
        _viewModel.Text = text;

        Assert.False(_viewModel.AddCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(15, "2026-11-30 09:15")]
    [InlineData(0, "2026-11-30 09:01")]
    [InlineData(double.NaN, "2026-11-30 09:10")]
    [InlineData(1e9, "2026-12-07 09:00")]
    public void InMinutes_IsCountedFromNow(double minutes, string expected)
    {
        _viewModel.Text = "  Tea ";
        _viewModel.Minutes = minutes;

        _viewModel.AddCommand.Execute(null);

        Reminder reminder = Assert.Single(_service.Items);
        Assert.Equal("Tea", reminder.Text);
        Assert.Equal(TestTime.At(expected), reminder.DueAt);
        Assert.Equal(ReminderRepeat.Once, reminder.Repeat);
        Assert.Empty(_viewModel.Text);
    }

    [Fact]
    public void AtATime_UsesTheNextPossibleDay()
    {
        _viewModel.Text = "Standup";
        _viewModel.IsAtTime = true;
        _viewModel.Time = new TimeSpan(8, 30, 0);
        _viewModel.RepeatIndex = (int)ReminderRepeat.Weekdays;

        _viewModel.AddCommand.Execute(null);

        Reminder reminder = Assert.Single(_service.Items);
        Assert.Equal(TestTime.At("2026-12-01 08:30"), reminder.DueAt);
        Assert.Equal(ReminderRepeat.Weekdays, reminder.Repeat);
        Assert.False(_viewModel.IsInMinutes);
    }

    // The combo box reports -1 for a moment while it is being created.
    [Fact]
    public void WithoutAChoice_TheReminderDoesNotRepeat()
    {
        _viewModel.Text = "Tea";
        _viewModel.RepeatIndex = -1;

        _viewModel.AddCommand.Execute(null);

        Assert.Equal(ReminderRepeat.Once, Assert.Single(_service.Items).Repeat);
    }

    [Fact]
    public void List_ShowsWhenEachReminderIsDue()
    {
        DateTimeOffset due = TestTime.At("2026-12-01 08:30");
        foreach (ReminderRepeat repeat in Enum.GetValues<ReminderRepeat>())
            _service.Add(repeat.ToString(), due.AddMinutes((int)repeat), repeat);

        Assert.False(_viewModel.IsEmpty);
        Assert.Equal(["Once", "Daily", "Weekdays", "Weekly"], _viewModel.Items.Select(item => item.Text));
        Assert.Equal(4, _viewModel.Items.Select(item => item.Details[^6..]).Distinct().Count());
        Assert.All(_viewModel.Items, item =>
        {
            Assert.Contains("08:3", item.Details, StringComparison.Ordinal);
            Assert.Contains(item.Text, item.DeleteText, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Remove_DeletesTheReminder()
    {
        _service.Add("Tea", TestTime.At("2026-12-01 08:30"), ReminderRepeat.Once);
        ReminderItem item = Assert.Single(_viewModel.Items);

        item.RemoveCommand.Execute(item.Id);

        Assert.Empty(_viewModel.Items);
        Assert.True(_viewModel.IsEmpty);
    }
}
