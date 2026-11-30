// Creates the certificates for an encrypted connection to RabbitMQ. Start it in the root folder:
//
//   dotnet run eng/new-broker-certificates.cs -- my-server.local 192.168.1.20
//
// Give all names and addresses under which other computers reach the broker. The result is in
// deploy/rabbitmq/certificates. Copy ca.pem to every computer that connects to the broker.
// server-key.pem is secret and has to stay on the server.
//
// The key of the certificate authority is never saved, so nobody can use it to create more
// certificates. To replace the certificates, run this again and copy the new ca.pem.

#:property GenerateDocumentationFile=true

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";
const int ValidYears = 2;

string[] names = [.. args.Where(argument => !argument.StartsWith("--", StringComparison.Ordinal))];
string folder = args.FirstOrDefault(argument => argument.StartsWith("--output=", StringComparison.Ordinal))
    ?["--output=".Length..] ?? Path.Combine("deploy", "rabbitmq", "certificates");

if (names.Length == 0)
{
    await Console.Error.WriteLineAsync("Give at least one name or address of the server, for example: my-server.local");
    return 1;
}

// A clock that is a little slow must not make the new certificates look invalid.
DateTimeOffset start = DateTimeOffset.UtcNow.AddDays(-1);
DateTimeOffset end = start.AddYears(ValidYears);

using ECDsa authorityKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
CertificateRequest authorityRequest = new("CN=DeskDuck broker authority", authorityKey, HashAlgorithmName.SHA256);
authorityRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
authorityRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
authorityRequest.CertificateExtensions.Add(
    new X509SubjectKeyIdentifierExtension(authorityRequest.PublicKey, false));
using X509Certificate2 authority = authorityRequest.CreateSelfSigned(start, end);

SubjectAlternativeNameBuilder alternativeNames = new();
foreach (string name in names.Append("localhost").Distinct(StringComparer.OrdinalIgnoreCase))
{
    if (IPAddress.TryParse(name, out IPAddress? address))
        alternativeNames.AddIpAddress(address);
    else
        alternativeNames.AddDnsName(name);
}

using ECDsa serverKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
CertificateRequest serverRequest = new($"CN={names[0]}", serverKey, HashAlgorithmName.SHA256);
serverRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
serverRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
serverRequest.CertificateExtensions.Add(
    new X509EnhancedKeyUsageExtension([new Oid(ServerAuthentication)], false));
serverRequest.CertificateExtensions.Add(alternativeNames.Build());
using X509Certificate2 server = serverRequest.Create(authority, start, end, RandomNumberGenerator.GetBytes(16));

Directory.CreateDirectory(folder);
await File.WriteAllTextAsync(Path.Combine(folder, "ca.pem"), authority.ExportCertificatePem());
await File.WriteAllTextAsync(Path.Combine(folder, "server.pem"), server.ExportCertificatePem());

// RabbitMQ runs as a different user inside the container and has to read the key. On a shared
// Linux computer, protect the folder of the repository with "chmod 700".
string keyFile = Path.Combine(folder, "server-key.pem");
await File.WriteAllTextAsync(keyFile, serverKey.ExportPkcs8PrivateKeyPem());
if (!OperatingSystem.IsWindows())
{
    File.SetUnixFileMode(
        keyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
}

Console.WriteLine($"Created the certificates in {Path.GetFullPath(folder)}. They are valid until {end:yyyy-MM-dd}.");
return 0;
