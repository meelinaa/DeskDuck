namespace DeskDuck.Core.UnitTests.Movement;

/// <summary>Returns prepared values in order and records the requested ranges.</summary>
internal sealed class ScriptedRandom(params int[] values) : Random
{
    private readonly Queue<int> _values = new(values);

    public List<(int Min, int Max)> Ranges { get; } = [];

    public override int Next(int minValue, int maxValue)
    {
        Ranges.Add((minValue, maxValue));
        return _values.Count > 0 ? _values.Dequeue() : minValue;
    }
}
