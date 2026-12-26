using System.Text;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Infrastructure.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace DeskDuck.Infrastructure.UnitTests.Messaging;

public sealed class RecentMessagesTests
{
    private readonly RecentMessages _messages = new();

    [Fact]
    public void SameId_FromTheSameSender_IsADuplicate()
    {
        Add("first", id: "1", source: "CI");

        Assert.True(Contains("changed text", id: " 1 ", source: " CI "));
        Assert.False(Contains("first", id: "2", source: "CI"));
    }

    // Simple IDs such as "1" are common. Otherwise, the message of the second sender would be lost.
    [Fact]
    public void SameId_FromAnotherSender_IsANewMessage()
    {
        Add("first", id: "1", source: "CI");

        Assert.False(Contains("first", id: "1", source: "Calendar"));
        Assert.False(Contains("first", id: "1"));
    }

    [Fact]
    public void IdOfRabbitMq_IsUsedWhenTheMessageHasNone()
    {
        Add("text", messageId: "abc");

        Assert.True(Contains("text", messageId: "abc"));
        Assert.False(Contains("text", id: "own", messageId: "abc"));
    }

    // The same text can be sent twice on purpose, for example "Build finished".
    [Fact]
    public void SameContentWithoutAnId_IsOnlyADuplicateWhenItIsDeliveredAgain()
    {
        Add("Build finished");

        Assert.False(Contains("Build finished"));
        Assert.True(Contains("Build finished", isRedelivered: true));
        Assert.False(Contains("Other", isRedelivered: true));
    }

    [Fact]
    public void OnlyTheNewestMessages_AreRemembered()
    {
        Add("first");
        for (int i = 0; i < RecentMessages.Capacity; i++)
            Add($"{i}");

        Assert.False(Contains("first", isRedelivered: true));
        Assert.True(Contains("0", isRedelivered: true));
    }

    [Fact]
    public void AddingAMessageTwice_NeedsOnlyOnePlace()
    {
        Add("first");
        for (int i = 0; i < RecentMessages.Capacity; i++)
            Add("same");

        Assert.True(Contains("first", isRedelivered: true));
    }

    private static BasicDeliverEventArgs CreateDelivery(string text, string? messageId, bool isRedelivered) => new(
        "consumer",
        1,
        isRedelivered,
        "",
        "queue",
        new BasicProperties { MessageId = messageId },
        Encoding.UTF8.GetBytes(text));

    private void Add(string text, string? id = null, string? source = null, string? messageId = null) =>
        _messages.Add(
            CreateDelivery(text, messageId, isRedelivered: false),
            new NotificationMessage { Text = text, Id = id, Source = source });

    private bool Contains(
        string text,
        string? id = null,
        string? source = null,
        string? messageId = null,
        bool isRedelivered = false) =>
        _messages.Contains(
            CreateDelivery(text, messageId, isRedelivered),
            new NotificationMessage { Text = text, Id = id, Source = source });
}
