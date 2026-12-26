using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Weather;
using DeskDuck.Infrastructure.Settings;
using DeskDuck.Infrastructure.UnitTests.Support;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Logging;

namespace DeskDuck.Infrastructure.UnitTests.Settings;

public sealed class SecretTests
{
    private readonly SecretProtector _protector = new();
    private readonly FakeSecretProtector _fakeProtector = new();
    private readonly ListLogger<SecretDecryption> _logger = new();

    [Theory]
    [InlineData("secret")]
    [InlineData("Käse \"🧀\" 密码")]
    public void DataProtection_ReturnsTheOriginalSecret(string secret)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Data protection is only available on Windows.");

        string stored = _protector.Protect(secret);

        Assert.True(_protector.IsProtected(stored));
        Assert.DoesNotContain(secret, stored, StringComparison.Ordinal);
        Assert.Equal(secret, _protector.Unprotect(stored));

        // The same secret looks different each time, so nobody can compare two of them.
        Assert.NotEqual(stored, _protector.Protect(secret));
    }

    [Theory]
    [InlineData("dpapi:")]
    [InlineData("dpapi:not base64!")]
    [InlineData("dpapi:AAAA")]
    public void DamagedSecret_CannotBeRead(string stored) => Assert.Null(_protector.Unprotect(stored));

    [Theory]
    [InlineData("")]
    [InlineData("plain")]
    [InlineData("DPAPI:plain")]
    public void UnencryptedText_IsReturnedAsItIs(string stored)
    {
        Assert.False(_protector.IsProtected(stored));
        Assert.Equal(stored, _protector.Unprotect(stored));
    }

    [Fact]
    public void WithoutDataProtection_NothingIsEncrypted()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Data protection is available on Windows.");

        Assert.False(_protector.IsAvailable);
        Assert.Null(_protector.Unprotect("dpapi:AAAA"));
        Assert.Throws<PlatformNotSupportedException>(() => _protector.Protect("secret"));
    }

    [Fact]
    public void Options_ContainTheDecryptedSecrets()
    {
        SecretDecryption decryption = new(_fakeProtector, _logger);
        WeatherOptions weather = new() { ApiKey = "locked:key" };
        BrokerOptions broker = new() { Password = "from an environment variable" };

        decryption.PostConfigure(null, weather);
        decryption.PostConfigure(null, broker);

        Assert.Equal("key", weather.ApiKey);
        Assert.Equal("from an environment variable", broker.Password);
        Assert.False(decryption.HasFailed);
    }

    [Fact]
    public void Options_WithNull_ContainAnEmptySecret()
    {
        SecretDecryption decryption = new(_fakeProtector, _logger);
        WeatherOptions weather = new() { ApiKey = null! };

        decryption.PostConfigure(null, weather);

        Assert.Empty(weather.ApiKey);
        Assert.False(decryption.HasFailed);
    }

    // For example, after the settings file was copied to another computer.
    [Fact]
    public async Task UnreadableSecret_IsEmptyAndTheUserIsTold()
    {
        _fakeProtector.IsForeign = true;
        FakeNotificationCenter notifications = new();
        SecretDecryption decryption = new(_fakeProtector, _logger);
        SecretWarning warning = new(decryption, notifications);
        BrokerOptions broker = new() { Password = "locked:secret" };

        decryption.PostConfigure(null, broker);
        await warning.StartAsync(CancellationToken.None);
        await warning.StopAsync(CancellationToken.None);

        Assert.Empty(broker.Password);
        Assert.Equal(NotificationSeverity.Warning, Assert.Single(_notificationsOf(notifications)).Severity);
        Assert.Equal(1, _logger.Count(LogLevel.Warning));
        Assert.DoesNotContain(
            _logger.Entries, entry => entry.Message.Contains("locked:secret", StringComparison.Ordinal));

        static IReadOnlyList<NotificationMessage> _notificationsOf(FakeNotificationCenter center) => center.Posted;
    }

    [Fact]
    public async Task WithoutAProblem_TheUserIsNotDisturbed()
    {
        FakeNotificationCenter notifications = new();
        SecretWarning warning = new(new SecretDecryption(_fakeProtector, _logger), notifications);

        await warning.StartAsync(CancellationToken.None);

        Assert.Empty(notifications.Posted);
    }
}
