using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.TestSupport;

namespace DeskDuck.Core.UnitTests.DoNotDisturb;

public sealed class DoNotDisturbViewModelTests : IDisposable
{
    private readonly FakeDoNotDisturb _doNotDisturb = new();
    private readonly DoNotDisturbViewModel _viewModel;

    public DoNotDisturbViewModelTests() => _viewModel = new DoNotDisturbViewModel(_doNotDisturb);

    public void Dispose() => _viewModel.Dispose();

    [Fact]
    public void Switch_TurnsItOnAndOff()
    {
        _viewModel.IsOn = true;
        _viewModel.IsOn = false;

        Assert.Equal(["on", "off"], _doNotDisturb.Calls);
    }

    // An automatic change must not look like a choice of the user.
    [Fact]
    public void AutomaticChange_OnlyUpdatesTheSwitch()
    {
        _doNotDisturb.Set(new DoNotDisturbByFullScreen());

        Assert.True(_viewModel.IsOn);
        Assert.Empty(_doNotDisturb.Calls);
    }

    [Theory]
    [InlineData("30", 60, "on 00:30:00")]
    [InlineData(null, 45, "on 00:45:00")]
    [InlineData(null, 45.4, "on 00:45:00")]
    [InlineData(null, -5, "on 00:01:00")]
    [InlineData(null, 5000, "on 1.00:00:00")]
    public void Timer_UsesTheButtonOrTheNumberBox(string? parameter, double minutes, string expected)
    {
        _viewModel.Minutes = minutes;

        _viewModel.TurnOnForCommand.Execute(parameter);

        Assert.Equal([expected], _doNotDisturb.Calls);
    }

    [Fact]
    public void Timer_WithAnEmptyNumberBox_DoesNothing()
    {
        _viewModel.Minutes = double.NaN;

        _viewModel.TurnOnForCommand.Execute(null);

        Assert.Empty(_doNotDisturb.Calls);
    }

    [Fact]
    public void EveryState_HasItsOwnText()
    {
        DoNotDisturbState[] states =
        [
            new DoNotDisturbOff(),
            new DoNotDisturbByUser(null),
            new DoNotDisturbByUser(TestTime.At("2026-11-30 14:30")),
            new DoNotDisturbByFocus(),
            new DoNotDisturbBySchedule(TestTime.At("2026-12-01 07:00")),
            new DoNotDisturbByFullScreen(),
        ];

        List<string> texts = [];
        foreach (DoNotDisturbState state in states)
        {
            _doNotDisturb.Set(state);
            texts.Add(_viewModel.StatusText);
        }

        Assert.Equal(states.Length, texts.Distinct().Count());
        Assert.Contains("14:30", texts[2], StringComparison.Ordinal);
        Assert.Contains("07:00", texts[4], StringComparison.Ordinal);
    }

    [Fact]
    public void AfterDispose_ChangesAreIgnored()
    {
        _viewModel.Dispose();

        _doNotDisturb.Set(new DoNotDisturbByFocus());

        Assert.False(_viewModel.IsOn);
    }
}
