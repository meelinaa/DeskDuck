using System.Text;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Infrastructure.Messaging;

namespace DeskDuck.Infrastructure.UnitTests.Messaging;

public sealed class NotificationSerializerTests
{
    [Fact]
    public void Message_SurvivesTheRoundTrip()
    {
        NotificationMessage original = new()
        {
            Source = "Test",
            Severity = NotificationSeverity.Warning,
            Title = "Titel",
            Text = "Übergröße 🦆",
            Link = "https://example.com/",
        };

        Assert.True(NotificationSerializer.TryDeserialize(
            NotificationSerializer.Serialize(original), out NotificationMessage? copy));

        Assert.Equal(original, copy);
    }

    [Fact]
    public void Serialize_WritesOnlyUsedProperties()
    {
        string json = Encoding.UTF8.GetString(
            NotificationSerializer.Serialize(new NotificationMessage { Text = "Hallo" }));

        Assert.Equal("""{"Severity":"None","Text":"Hallo"}""", json);
    }

    // Other programs may use different spellings and additional fields.
    [Theory]
    [InlineData("""{"text":"Hallo"}""")]
    [InlineData("""{"TEXT":"Hallo","severity":"High"}""")]
    [InlineData("""{"message":"Hallo","severity":null,"extra":{"a":[1]}}""")]
    public void TryDeserialize_AcceptsMessagesFromOtherPrograms(string json)
    {
        Assert.True(NotificationSerializer.TryDeserialize(
            Encoding.UTF8.GetBytes(json), out NotificationMessage? message));

        Assert.Equal("Hallo", message.DisplayText);
        Assert.Equal(NotificationSeverity.None, message.Severity);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ invalid json ")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("{}")]
    [InlineData("""{"source":"Only a source"}""")]
    [InlineData("""{"text":42}""")]
    public void TryDeserialize_RejectsEverythingThatCannotBeShown(string json)
    {
        Assert.False(NotificationSerializer.TryDeserialize(
            Encoding.UTF8.GetBytes(json), out NotificationMessage? message));

        Assert.Null(message);
    }
}
