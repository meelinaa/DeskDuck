using CommunityToolkit.Mvvm.ComponentModel;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;

namespace DeskDuck.Core.Features.Settings.Sections;

/// <summary>The connection for notifications from other programs.</summary>
public sealed partial class BrokerSection : SettingsSection
{
    private bool _isLoading;
    private bool _isUnencryptedAllowed;

    /// <summary>Gets or sets a value indicating whether notifications are received.</summary>
    [ObservableProperty]
    public partial bool Enabled { get; set; }

    /// <summary>Gets or sets the host name.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnencrypted))]
    public partial string HostName { get; set; } = string.Empty;

    /// <summary>Gets or sets the port.</summary>
    [ObservableProperty]
    public partial double Port { get; set; }

    /// <summary>Gets or sets the user name.</summary>
    [ObservableProperty]
    public partial string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets the password.</summary>
    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the queue.</summary>
    [ObservableProperty]
    public partial string QueueName { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the connection is encrypted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnencrypted))]
    public partial bool UseTls { get; set; }

    /// <summary>Gets or sets the file with the certificate authority.</summary>
    [ObservableProperty]
    public partial string CaCertificateFile { get; set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the connection would leave this computer without
    /// encryption. It is not used in that case.
    /// </summary>
    public bool IsUnencrypted => !new BrokerOptions
    {
        HostName = HostName,
        UseTls = UseTls,
        AllowUnencryptedNetwork = _isUnencryptedAllowed,
    }.IsConnectionAllowed();

    /// <inheritdoc/>
    internal override void Load(UserSettings settings)
    {
        _isLoading = true;
        BrokerOptions broker = settings.Broker;
        _isUnencryptedAllowed = broker.AllowUnencryptedNetwork;
        Enabled = broker.Enabled;
        HostName = broker.HostName;
        Port = broker.Port;
        UserName = broker.UserName;
        Password = broker.Password;
        QueueName = broker.QueueName;
        UseTls = broker.UseTls;
        CaCertificateFile = broker.CaCertificateFile;
        _isLoading = false;
    }

    /// <inheritdoc/>
    internal override UserSettings Apply(UserSettings settings) => settings with
    {
        Broker = settings.Broker with
        {
            Enabled = Enabled,
            HostName = HostName.Trim(),
            Port = ToWholeNumber(Port, 1, 65535, settings.Broker.Port),
            UserName = UserName.Trim(),
            Password = Password,
            QueueName = QueueName.Trim(),
            UseTls = UseTls,
            CaCertificateFile = CaCertificateFile.Trim(),
        },
    };

    /// <inheritdoc/>
    internal override string? GetError() =>
        string.IsNullOrWhiteSpace(HostName)
        || string.IsNullOrWhiteSpace(UserName)
        || string.IsNullOrWhiteSpace(QueueName)
            ? Strings.ErrorBrokerFields
            : null;

    partial void OnUseTlsChanged(bool value)
    {
        // Only the usual ports are switched. A port chosen by the user stays as it is.
        if (_isLoading)
            return;

        Port = (value, (int)Port) switch
        {
            (true, BrokerOptions.DefaultPort) => BrokerOptions.DefaultTlsPort,
            (false, BrokerOptions.DefaultTlsPort) => BrokerOptions.DefaultPort,
            _ => Port,
        };
    }
}
