namespace DeskDuck.Core.UnitTests.Common;

public sealed record SampleOptions
{
    public bool Enabled { get; init; } = true;

    public string Value { get; init; } = "first";
}
