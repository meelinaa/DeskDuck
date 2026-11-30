using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.Infrastructure.Messaging;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
using RabbitMQ.Client;

namespace DeskDuck.Infrastructure.UnitTests.Messaging;

public sealed class RabbitMqConnectorTests : IDisposable
{
    private static readonly BrokerOptions Options = new()
    {
        HostName = "broker.local",
        Port = 5673,
        UserName = "user",
        Password = "secret",
    };

    private readonly TemporaryDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    // Previously the consumer ignored the port: messages went to one broker and were expected from another.
    [Fact]
    public void CreateFactory_UsesAllConnectionSettings()
    {
        ConnectionFactory factory = RabbitMqConnector.CreateFactory(Options, "client");

        Assert.Equal("broker.local", factory.HostName);
        Assert.Equal(5673, factory.Port);
        Assert.Equal("user", factory.UserName);
        Assert.Equal("secret", factory.Password);
        Assert.Equal("client", factory.ClientProvidedName);
        Assert.False(factory.Ssl.Enabled);
    }

    [Fact]
    public void CreateFactory_TurnsOffTheBuiltInRecovery()
    {
        ConnectionFactory factory = RabbitMqConnector.CreateFactory(Options, "client");

        Assert.False(factory.AutomaticRecoveryEnabled);
        Assert.False(factory.TopologyRecoveryEnabled);
    }

    // Without TLS, anyone on the network could read the password. It must not even be sent.
    [Fact]
    public async Task UnencryptedConnectionToAnotherComputer_IsNotOpened()
    {
        UnencryptedConnectionException error = await Assert.ThrowsAsync<UnencryptedConnectionException>(
            () => new RabbitMqConnector().ConnectAsync(Options, "client", CancellationToken.None));

        Assert.Contains("broker.local", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "broker.local")]
    [InlineData("certificate.local", "certificate.local")]
    public void Tls_ChecksTheNameOfTheServer(string serverName, string expected)
    {
        SslOption tls = RabbitMqConnector
            .CreateFactory(Options with { UseTls = true, TlsServerName = serverName }, "client").Ssl;

        Assert.True(tls.Enabled);
        Assert.Equal(expected, tls.ServerName);
        Assert.Equal(SslPolicyErrors.None, tls.AcceptablePolicyErrors);

        // Without an own authority, the usual check of the operating system applies.
        Assert.Null(tls.CertificateValidationCallback);
    }

    // Otherwise, it would look as if the broker was not running.
    [Theory]
    [InlineData("missing.pem")]
    [InlineData("missing/folder/ca.pem")]
    public void Tls_WithAMissingCertificateFile_IsAProblemWithTheCertificate(string file)
    {
        BrokerOptions options = Options with { UseTls = true, CaCertificateFile = _directory.GetFile(file) };

        AuthenticationException error = Assert.Throws<AuthenticationException>(
            () => RabbitMqConnector.CreateFactory(options, "client"));

        Assert.Contains(options.CaCertificateFile, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OwnAuthority_AcceptsItsServerCertificate()
    {
        using TestCertificates authority = new();
        using X509Certificate2 server = authority.Create("localhost");

        await HandshakeAsync(server, authority.AuthorityPem, "localhost");
    }

    public static TheoryData<string> Attacks() =>
        ["another authority", "another name", "a client certificate", "an empty file"];

    // Each of these would allow a stranger to act as the broker and read the password.
    [Theory]
    [MemberData(nameof(Attacks))]
    public async Task OwnAuthority_RejectsEverythingElse(string attack)
    {
        using TestCertificates authority = new();
        using TestCertificates attacker = new();
        using X509Certificate2 server = attack switch
        {
            "another authority" => attacker.Create("localhost"),
            "a client certificate" => authority.Create("localhost", isForServers: false),
            _ => authority.Create("localhost"),
        };

        await Assert.ThrowsAsync<AuthenticationException>(() => HandshakeAsync(
            server,
            attack == "an empty file" ? "" : authority.AuthorityPem,
            attack == "another name" ? "broker.local" : "localhost"));
    }

    /// <summary>Opens a real TLS connection, the same way as the RabbitMQ library does.</summary>
    private async Task HandshakeAsync(X509Certificate2 certificate, string authorityPem, string serverName)
    {
        string file = _directory.GetFile("ca.pem");
        await File.WriteAllTextAsync(file, authorityPem);
        SslOption tls = RabbitMqConnector.CreateFactory(
            Options with { HostName = serverName, UseTls = true, CaCertificateFile = file }, "client").Ssl;

        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        using TcpClient client = new();
        Task<TcpClient> accepting = listener.AcceptTcpClientAsync();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using TcpClient accepted = await accepting;

        await using SslStream serverStream = new(accepted.GetStream());
        await using SslStream clientStream = new(
            client.GetStream(), leaveInnerStreamOpen: false, tls.CertificateValidationCallback);

        Task serving = serverStream.AuthenticateAsServerAsync(certificate);
        try
        {
            await clientStream
                .AuthenticateAsClientAsync(tls.ServerName, null, tls.Version, checkCertificateRevocation: false)
                .WaitAsync(Wait.Timeout);
            await serving.WaitAsync(Wait.Timeout);
        }
        catch
        {
            client.Close();
            await serving.WaitAsync(Wait.Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }
    }
}
