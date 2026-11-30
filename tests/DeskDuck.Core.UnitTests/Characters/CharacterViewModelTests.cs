using DeskDuck.Core.Features.Characters;
using DeskDuck.Core.Features.Movement;

namespace DeskDuck.Core.UnitTests.Characters;

public sealed class CharacterViewModelTests
{
    private readonly FakeCharacterCatalog _catalog = new("duck", "cat");
    private readonly CharacterViewModel _viewModel;

    public CharacterViewModelTests() => _viewModel = new CharacterViewModel(_catalog);

    [Fact]
    public void BeforeASelection_ThereIsNoPicture()
    {
        _viewModel.OnStateChanged(DuckState.WalkingLeft);

        Assert.Null(_viewModel.Image);
    }

    [Theory]
    [InlineData(DuckState.Stopped, "idle")]
    [InlineData(DuckState.Waiting, "idle")]
    [InlineData(DuckState.WalkingLeft, "walk-left")]
    [InlineData(DuckState.WalkingRight, "walk-right")]
    [InlineData(DuckState.Held, "held")]
    public void Picture_MatchesTheState(DuckState state, string expected)
    {
        _viewModel.Select("cat");

        _viewModel.OnStateChanged(state);

        Assert.Equal($"/cat/{expected}.gif", _viewModel.Image?.AbsolutePath);
    }

    [Fact]
    public void AnotherCharacter_KeepsTheState()
    {
        _viewModel.Select("duck");
        _viewModel.OnStateChanged(DuckState.Held);

        _viewModel.Select("cat");

        Assert.Equal("cat", _viewModel.Name);
        Assert.Equal("/cat/held.gif", _viewModel.Image?.AbsolutePath);
    }

    // For example, a custom character whose folder was deleted.
    [Fact]
    public void UnknownCharacter_IsReplacedByTheFirstOne()
    {
        _viewModel.Select("custom:gone");

        Assert.Equal("duck", _viewModel.Name);
    }

    [Fact]
    public void Position_IsShownAsText()
    {
        _viewModel.OnPositionChanged(-12, 34);

        Assert.Equal("X: -12, Y: 34", _viewModel.CoordinatesText);
    }

    [Fact]
    public void IncludedCharacters_HaveDifferentNames()
    {
        Assert.Equal(
            Character.IncludedIds.Count,
            Character.IncludedIds.Select(Character.GetIncludedName).Except(Character.IncludedIds).Count());
        Assert.Equal("unknown", Character.GetIncludedName("unknown"));
    }
}
