using System.Text.Json.Serialization;
using DeskDuck.Core.Features.Chat;
using DeskDuck.Core.Features.DoNotDisturb;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Reminders;
using DeskDuck.Infrastructure.Messaging;

namespace DeskDuck.Infrastructure.Storage;

/// <summary>Source-generated JSON code for the stored documents.</summary>
// A null where the code never expects one counts as a damaged file. Previously {"Records":null}
// was read without an error, and the app failed at every start until the file was deleted.
[JsonSourceGenerationOptions(
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(BrokerDocument))]
[JsonSerializable(typeof(NotificationHistoryDocument))]
[JsonSerializable(typeof(DoNotDisturbDocument))]
[JsonSerializable(typeof(ReminderDocument))]
[JsonSerializable(typeof(ChatDocument))]
internal sealed partial class StorageJsonContext : JsonSerializerContext;
