using System.ComponentModel.DataAnnotations;
using System.Net;

namespace DeskDuck.Core.Features.Notifications;

/// <summary>
/// The connection to the message broker that delivers notifications from other programs. Bound to
/// the "RabbitMQ" section. The notifications of the app itself do not need it.
/// </summary>
public sealed record BrokerOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "RabbitMQ";

    /// <summary>The usual port without encryption.</summary>
    public const int DefaultPort = 5672;

    /// <summary>The usual port with encryption.</summary>
    public const int DefaultTlsPort = 5671;

    /// <summary>Whether notifications from other programs are received.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The host name of the broker.</summary>
    [Required(AllowEmptyStrings = false)]
    public string HostName { get; set; } = "localhost";

    /// <summary>The port of the broker.</summary>
    [Range(1, 65535)]
    public int Port { get; set; } = DefaultPort;

    /// <summary>The user name.</summary>
    [Required(AllowEmptyStrings = false)]
    public string UserName { get; set; } = "deskduck";

    /// <summary>The password. It is stored in encrypted form.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>The queue that holds the notifications.</summary>
    [Required(AllowEmptyStrings = false)]
    public string QueueName { get; set; } = "deskduck.notifications";

    /// <summary>Whether the connection is encrypted with TLS.</summary>
    public bool UseTls { get; set; }

    /// <summary>The name in the certificate of the broker. If empty, the host name is used.</summary>
    public string TlsServerName { get; set; } = string.Empty;

    /// <summary>
    /// A PEM file with the certificate authority that signed the certificate of the broker. If
    /// empty, the authorities known to Windows are used.
    /// </summary>
    public string CaCertificateFile { get; set; } = string.Empty;

    /// <summary>
    /// Allows a connection without TLS to another computer. The password and all notifications
    /// can then be read by others on the network.
    /// </summary>
    public bool AllowUnencryptedNetwork { get; set; }

    /// <summary>Returns whether the connection is encrypted, stays on this computer or was explicitly allowed.</summary>
    public bool IsConnectionAllowed() => UseTls || AllowUnencryptedNetwork || IsLocalHost();

    /// <summary>
    /// Returns the options as text without the password. The text that records generate by
    /// default contains every property, so the password could end up in a log file.
    /// </summary>
    public override string ToString() =>
        $"{nameof(BrokerOptions)} {{ Endpoint = {HostName}:{Port}, Tls = {UseTls}, UserName = {UserName}, QueueName = {QueueName} }}";

    private bool IsLocalHost() =>
        HostName.Trim().Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(HostName.Trim().Trim('[', ']'), out IPAddress? address) && IPAddress.IsLoopback(address));
}
