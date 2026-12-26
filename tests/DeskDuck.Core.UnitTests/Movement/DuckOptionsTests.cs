using System.ComponentModel.DataAnnotations;
using DeskDuck.Core.Features.Movement;

namespace DeskDuck.Core.UnitTests.Movement;

public sealed class DuckOptionsTests
{
    [Theory]
    [InlineData(2.0, 5, 15, true)]
    [InlineData(0.1, 0, 0, true)]
    [InlineData(50, 3600, 3600, true)]
    [InlineData(0, 5, 15, false)] // would never arrive
    [InlineData(-1, 5, 15, false)] // would never arrive
    [InlineData(51, 5, 15, false)]
    [InlineData(double.NaN, 5, 15, false)]
    [InlineData(2.0, 20, 10, false)] // previously froze the duck
    [InlineData(2.0, -1, 10, false)]
    [InlineData(2.0, 0, 3601, false)]
    public void Validation_AcceptsOnlyUsableValues(double speed, int minWait, int maxWait, bool expected)
    {
        DuckOptions options = new() { Speed = speed, MinWaitSeconds = minWait, MaxWaitSeconds = maxWait };

        bool isValid = Validator.TryValidateObject(
            options, new ValidationContext(options), [], validateAllProperties: true);

        Assert.Equal(expected, isValid);
    }
}
