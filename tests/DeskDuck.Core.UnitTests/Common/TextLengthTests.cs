using DeskDuck.Core.Common;

namespace DeskDuck.Core.UnitTests.Common;

public sealed class TextLengthTests
{
    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("abcde")]
    public void ShortText_StaysTheSame(string text) => Assert.Same(text, TextLength.Shorten(text, 5));

    [Fact]
    public void LongText_IsCutAndMarked() => Assert.Equal("abcde …", TextLength.Shorten("abcdefg", 5));

    [Fact]
    public void SpacesBeforeTheMark_AreRemoved() => Assert.Equal("abc …", TextLength.Shorten("abc  defg", 5));

    // Previously half of an emoji could remain at the end.
    [Fact]
    public void Emoji_IsNeverCutInHalf()
    {
        string shortened = TextLength.Shorten("abcd😀efg", 5);

        Assert.Equal("abcd …", shortened);
        Assert.DoesNotContain(shortened, char.IsSurrogate);
    }

    [Fact]
    public void MissingText_StaysMissing() => Assert.Null(TextLength.Limit(null, 5));
}
