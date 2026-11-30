using System.Text.Json;
using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class NotificationSeverityJsonConverterTests
{
    [Theory]
    [InlineData("\"Warning\"", NotificationSeverity.Warning)]
    [InlineData("\"warning\"", NotificationSeverity.Warning)]
    [InlineData("\" SUCCESS \"", NotificationSeverity.Success)]
    [InlineData("\"info\"", NotificationSeverity.Info)]
    [InlineData("\"Error\"", NotificationSeverity.Error)]
    [InlineData("\"High\"", NotificationSeverity.None)]
    [InlineData("\"\"", NotificationSeverity.None)]
    [InlineData("\"3\"", NotificationSeverity.None)]
    [InlineData("\"+1\"", NotificationSeverity.None)]
    [InlineData("\"Info, Success\"", NotificationSeverity.None)]
    [InlineData("null", NotificationSeverity.None)]
    [InlineData("3", NotificationSeverity.None)]
    [InlineData("{\"level\":[1,2]}", NotificationSeverity.None)]
    public void Read_ToleratesEveryInput(string json, NotificationSeverity expected) =>
        Assert.Equal(expected, JsonSerializer.Deserialize<NotificationSeverity>(json));

    [Fact]
    public void Write_UsesTheName() =>
        Assert.Equal("\"Warning\"", JsonSerializer.Serialize(NotificationSeverity.Warning));
}
