namespace DeskDuck.Core.UnitTests.Movement;

/// <summary>Returns prepared values in order and records the requested ranges.</summary>
internal sealed class ScriptedRandom(params int[] values) : Random
{
    private readonly Queue<int> _values = new(values);

    public List<(int Min, int Max)> Ranges { get; } = [];

    /// <summary>Gets the most calls before it fails. It ends an endless loop in a test.</summary>
    public int MaxCalls { get; init; } = int.MaxValue;

    public override int Next(int minValue, int maxValue)
    {
        if (Ranges.Count >= MaxCalls)
            throw new InvalidOperationException("Called too often.");

        Ranges.Add((minValue, maxValue));
        return _values.Count > 0 ? _values.Dequeue() : minValue;
    }
}
