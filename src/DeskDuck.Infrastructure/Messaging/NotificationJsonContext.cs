using System.Text.Json.Serialization;
using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>Source-generated JSON code for notifications.</summary>
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(NotificationMessage))]
internal sealed partial class NotificationJsonContext : JsonSerializerContext;
