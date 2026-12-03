using System.Security.Cryptography.X509Certificates;
using System.Text;
using DeskDuck.Core.Features.Notifications;
using DeskDuck.TestSupport;
using DotNet.Testcontainers.Builders;
using Testcontainers.RabbitMq;

namespace DeskDuck.IntegrationTests;

/// <summary>
/// Starts one RabbitMQ container for all tests. Each test uses its own queue. The container also
/// has an encrypted port, with the real settings from "deploy/rabbitmq/tls.conf".
/// </summary>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    /// <summary>
    /// When this environment variable is "true", a missing Docker fails the tests instead of
    /// skipping them. CI sets it, so the tests can never be left out unnoticed.
    /// </summary>
    public const string RequireDockerVariable = "DESKDUCK_REQUIRE_DOCKER";

    private const string Image = "rabbitmq:3.13.7-alpine";
    private const string UserName = "test-user";
    private const string Password = "test-password";
    // Where tls.conf expects them. In Docker Compose, the container copies them there first.
    private const string CertificateFolder = "/run/deskduck";
    private const int Port = 5672;
    private const int TlsPort = 5671;

    private readonly string _folder = Directory.CreateTempSubdirectory("deskduck-broker-").FullName;
    private RabbitMqContainer? _container;
    private Exception? _startError;

    private string AuthorityFile => Path.Combine(_folder, "ca.pem");

    public async ValueTask InitializeAsync()
    {
        try
        {
            using TestCertificates authority = new();
            await File.WriteAllTextAsync(AuthorityFile, authority.AuthorityPem);

            // The name of the server is always the same, no matter where Docker is running.
            using X509Certificate2 server = authority.Create("broker.test");
            using var key = server.GetECDsaPrivateKey();

            _container = new RabbitMqBuilder(Image)
                .WithUsername(UserName)
                .WithPassword(Password)
                .WithPortBinding(TlsPort, assignRandomHostPort: true)
                .WithResourceMapping(Encoding.UTF8.GetBytes(authority.AuthorityPem), FilePath.Of($"{CertificateFolder}/ca.pem"))
                .WithResourceMapping(
                    Encoding.UTF8.GetBytes(server.ExportCertificatePem()), FilePath.Of($"{CertificateFolder}/server.pem"))
                .WithResourceMapping(
                    Encoding.UTF8.GetBytes(key!.ExportPkcs8PrivateKeyPem()), FilePath.Of($"{CertificateFolder}/server-key.pem"))
                .WithResourceMapping(
                    await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "tls.conf")),
                    FilePath.Of("/etc/rabbitmq/conf.d/20-tls.conf"))
                .Build();
            await _container.StartAsync();
        }
        catch (Exception ex) when (!IsDockerRequired())
        {
            _startError = ex;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();

        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    /// Returns the connection settings with a new queue name, or skips the test without Docker.
    /// The port is random, so this also proves that a custom port works everywhere.
    /// </summary>
    internal BrokerOptions CreateOptions()
    {
        if (_startError is not null)
            Assert.Skip($"RabbitMQ container not available: {_startError.Message}");

        return new BrokerOptions
        {
            HostName = _container!.Hostname,
            Port = _container.GetMappedPublicPort(Port),
            UserName = UserName,
            Password = Password,
            QueueName = $"test-{Guid.NewGuid():N}",

            // In a container, Docker is not "localhost". Nothing here leaves the computer.
            AllowUnencryptedNetwork = true,
        };
    }

    /// <summary>Returns the same settings for the encrypted port.</summary>
    /// <param name="options">The settings without encryption.</param>
    internal BrokerOptions Encrypt(BrokerOptions options) => options with
    {
        Port = _container!.GetMappedPublicPort(TlsPort),
        UseTls = true,
        TlsServerName = "broker.test",
        CaCertificateFile = AuthorityFile,
        AllowUnencryptedNetwork = false,
    };

    /// <summary>Breaks all connections, for example like a network problem.</summary>
    internal async Task CloseAllConnectionsAsync()
    {
        var result = await _container!.ExecAsync(["rabbitmqctl", "close_all_connections", "test"]);
        Assert.Equal(0, result.ExitCode);
    }

    private static bool IsDockerRequired() => string.Equals(
        Environment.GetEnvironmentVariable(RequireDockerVariable), "true", StringComparison.OrdinalIgnoreCase);
}
