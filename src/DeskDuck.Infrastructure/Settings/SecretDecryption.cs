using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Features.Weather;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskDuck.Infrastructure.Settings;

/// <summary>
/// Decrypts the secrets after the options were read. Everything else only ever sees the actual
/// values. A secret that cannot be read is left empty, so the app still starts and the user can
/// enter it again.
/// </summary>
internal sealed partial class SecretDecryption(
    ISecretProtector protector,
    ILogger<SecretDecryption> logger) : IPostConfigureOptions<WeatherOptions>, IPostConfigureOptions<BrokerOptions>
{
    private readonly ILogger _logger = logger;

    /// <summary>Gets a value indicating whether a secret could not be read.</summary>
    public bool HasFailed { get; private set; }

    /// <inheritdoc/>
    public void PostConfigure(string? name, WeatherOptions options) =>
        options.ApiKey = Decrypt(options.ApiKey, nameof(options.ApiKey));

    /// <inheritdoc/>
    public void PostConfigure(string? name, BrokerOptions options) =>
        options.Password = Decrypt(options.Password, nameof(options.Password));

    private string Decrypt(string? stored, string name)
    {
        // The configuration can contain null even where the type does not allow it.
        if (string.IsNullOrEmpty(stored))
            return string.Empty;

        if (protector.Unprotect(stored) is { } secret)
            return secret;

        HasFailed = true;
        LogSecretUnreadable(name);
        return string.Empty;
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The stored {Name} cannot be decrypted by this user on this computer; it has to be entered again")]
    private partial void LogSecretUnreadable(string name);
}
