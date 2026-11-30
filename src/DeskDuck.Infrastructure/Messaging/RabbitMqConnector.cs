using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using DeskDuck.Core.Features.Notifications;
using RabbitMQ.Client;

namespace DeskDuck.Infrastructure.Messaging;

/// <summary>Opens connections with the RabbitMQ client library.</summary>
internal sealed class RabbitMqConnector : IRabbitMqConnector
{
    /// <summary>The standardized purpose of a server certificate.</summary>
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";

    /// <inheritdoc/>
    public async Task<IConnection> ConnectAsync(
        BrokerOptions options,
        string clientName,
        CancellationToken cancellationToken)
    {
        // Checked here, so there is no way around it: the password is never sent in plain text.
        if (!options.IsConnectionAllowed())
            throw new UnencryptedConnectionException(options.HostName);

        return await CreateFactory(options, clientName).CreateConnectionAsync(cancellationToken);
    }

    /// <summary>Translates the options into a connection factory.</summary>
    /// <param name="options">The connection settings.</param>
    /// <param name="clientName">The client name.</param>
    internal static ConnectionFactory CreateFactory(BrokerOptions options, string clientName) => new()
    {
        HostName = options.HostName,
        Port = options.Port,
        UserName = options.UserName,
        Password = options.Password,
        ClientProvidedName = clientName,
        RequestedConnectionTimeout = TimeSpan.FromSeconds(10),
        Ssl = CreateTlsOptions(options),

        // Publisher and consumer reconnect on their own. The recovery built into the library would
        // compete with that and keep connections alive that have already been replaced.
        AutomaticRecoveryEnabled = false,
        TopologyRecoveryEnabled = false,
    };

    private static SslOption CreateTlsOptions(BrokerOptions options)
    {
        SslOption tls = new()
        {
            Enabled = options.UseTls,
            ServerName = string.IsNullOrWhiteSpace(options.TlsServerName)
                ? options.HostName
                : options.TlsServerName,

            // Lets the operating system choose the best version. Old ones are turned off there.
            Version = SslProtocols.None,
        };

        if (options.UseTls && !string.IsNullOrWhiteSpace(options.CaCertificateFile))
        {
            X509Certificate2Collection authorities = ReadAuthorities(options.CaCertificateFile);
            tls.CertificateValidationCallback = (_, certificate, chain, errors) =>
                IsTrusted(certificate, chain, errors, authorities);
        }

        return tls;
    }

    /// <summary>
    /// Reads the file. A problem with it is a problem with the certificate. It must not look as if
    /// the broker was not running.
    /// </summary>
    private static X509Certificate2Collection ReadAuthorities(string file)
    {
        X509Certificate2Collection authorities = [];
        try
        {
            authorities.ImportFromPemFile(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new AuthenticationException($"The certificate file '{file}' cannot be read.", ex);
        }

        return authorities;
    }

    /// <summary>
    /// Accepts a certificate that was signed by one of the given authorities. Everything else,
    /// above all the name of the server, was already checked and has to be right.
    /// </summary>
    private static bool IsTrusted(
        X509Certificate? certificate,
        X509Chain? chain,
        SslPolicyErrors errors,
        X509Certificate2Collection authorities)
    {
        if (certificate is null
            || chain is null
            || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != SslPolicyErrors.None)
        {
            return false;
        }

        using X509Chain ownChain = new();
        ownChain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        ownChain.ChainPolicy.CustomTrustStore.AddRange(authorities);

        // A certificate that the same authority issued for something else, for example for a
        // client, must not be enough to act as the server.
        ownChain.ChainPolicy.ApplicationPolicy.Add(new Oid(ServerAuthentication));

        // Private authorities usually do not offer a list of revoked certificates.
        ownChain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        // The server also sends the certificates between its own and the authority.
        foreach (X509ChainElement element in chain.ChainElements)
            ownChain.ChainPolicy.ExtraStore.Add(element.Certificate);

        using X509Certificate2 server = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        return ownChain.Build(server);
    }
}
