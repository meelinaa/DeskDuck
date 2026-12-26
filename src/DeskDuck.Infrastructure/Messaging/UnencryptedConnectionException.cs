using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>The connection was not opened because it would leave this computer without encryption.</summary>
#pragma warning disable S3871 // Only used inside this project. The app shows its own text for it.
internal sealed class UnencryptedConnectionException(string hostName) : Exception(
#pragma warning restore S3871
    $"The connection to '{hostName}' was not opened, because it would not be encrypted. "
    + $"Set {BrokerOptions.SectionName}:{nameof(BrokerOptions.UseTls)} to true.");
