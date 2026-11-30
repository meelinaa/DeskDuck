using DeskDuck.Core.Features.DoNotDisturb;

namespace DeskDuck.TestSupport;

/// <summary>A "do not disturb" service whose state is set by the test.</summary>
public sealed class FakeDoNotDisturb : IDoNotDisturb
{
    public event Action? Changed;

    public DoNotDisturbState State { get; private set; } = new DoNotDisturbOff();

    /// <summary>Gets every call in order, for example "on 00:30:00", "off" or "focus True".</summary>
    public List<string> Calls { get; } = [];

    public void TurnOn(TimeSpan? duration = null)
    {
        Calls.Add(duration is { } time ? $"on {time}" : "on");
        Set(new DoNotDisturbByUser(null));
    }

    public void TurnOff()
    {
        Calls.Add("off");
        Set(new DoNotDisturbOff());
    }

    public void SetFocus(bool isFocusing) => Calls.Add($"focus {isFocusing}");

    public void Refresh()
    {
        // The state only changes when the test says so.
    }

    public void Set(DoNotDisturbState state)
    {
        State = state;
        Changed?.Invoke();
    }
}
