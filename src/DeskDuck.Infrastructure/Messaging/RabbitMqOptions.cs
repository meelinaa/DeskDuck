using System.ComponentModel.DataAnnotations;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>Connection settings of the RabbitMQ broker. Bound to the "RabbitMQ" section.</summary>
public sealed record RabbitMqOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "RabbitMQ";

    /// <summary>The host name of the broker.</summary>
    [Required(AllowEmptyStrings = false)]
    public string HostName { get; set; } = "localhost";

    /// <summary>The port of the broker.</summary>
    [Range(1, 65535)]
    public int Port { get; set; } = 5672;

    /// <summary>The user name.</summary>
    [Required(AllowEmptyStrings = false)]
    public string UserName { get; set; } = "deskduck";

    /// <summary>The password.</summary>
    [Required(AllowEmptyStrings = false)]
    public string Password { get; set; } = string.Empty;

    /// <summary>The queue that holds the notifications.</summary>
    [Required(AllowEmptyStrings = false)]
    public string QueueName { get; set; } = "deskduck.notifications";

    /// <summary>
    /// Returns the options as text without the password. The text that records generate by
    /// default contains every property, so the password could end up in a log file.
    /// </summary>
    public override string ToString() =>
        $"{nameof(RabbitMqOptions)} {{ Endpoint = {HostName}:{Port}, UserName = {UserName}, QueueName = {QueueName} }}";
}
