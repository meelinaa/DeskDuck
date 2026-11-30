using DeskDuck.Core.Features.Notifications;
using DeskDuck.Core.Localization;
using Microsoft.Extensions.Hosting;

namespace DeskDuck.Infrastructure.Settings;

/// <summary>
/// Tells the user at startup when a stored secret cannot be decrypted, for example because the
/// settings file was copied from another computer.
/// </summary>
internal sealed class SecretWarning(
    SecretDecryption decryption,
    INotificationCenter notifications) : IHostedService
{
    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // All options were already read by now, because they are checked at startup.
        if (decryption.HasFailed)
            notifications.Post(AppMessages.Create(Strings.SecretUnreadable, NotificationSeverity.Warning));

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
