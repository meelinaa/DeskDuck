using System.Security.Cryptography;
using System.Text;

namespace DeskDuck.Infrastructure.Settings;

/// <summary>Encrypts passwords and keys before they are stored.</summary>
internal interface ISecretProtector
{
    /// <summary>Gets a value indicating whether secrets can be encrypted on this computer.</summary>
    bool IsAvailable { get; }

    /// <summary>Returns whether a stored text is an encrypted secret.</summary>
    /// <param name="stored">The stored text.</param>
    bool IsProtected(string stored);

    /// <summary>Encrypts a secret.</summary>
    /// <param name="secret">The secret.</param>
    string Protect(string secret);

    /// <summary>Decrypts a secret. A text that is not encrypted is returned as it is.</summary>
    /// <param name="stored">The stored text.</param>
    /// <returns>The secret, or <c>null</c> when it cannot be read by this user on this computer.</returns>
    string? Unprotect(string stored);
}

/// <summary>
/// Encrypts secrets with the data protection of Windows (DPAPI). Windows derives the key from the
/// account of the user. Neither another user nor another computer can read the secrets, and the
/// app does not have to store a key. Programs of the same user are not kept out.
/// </summary>
internal sealed class SecretProtector : ISecretProtector
{
    /// <summary>Marks an encrypted text.</summary>
    internal const string Prefix = "dpapi:";

    // Not a secret. It only prevents other data of the same user from being accepted here.
    private static readonly byte[] Purpose = "DeskDuck settings"u8.ToArray();

    /// <inheritdoc/>
    public bool IsAvailable => OperatingSystem.IsWindows();

    /// <inheritdoc/>
    public bool IsProtected(string stored) => stored.StartsWith(Prefix, StringComparison.Ordinal);

    /// <inheritdoc/>
    public string Protect(string secret)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Secrets can only be encrypted on Windows.");

        byte[] encrypted = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(secret), Purpose, DataProtectionScope.CurrentUser);
        return Prefix + Convert.ToBase64String(encrypted);
    }

    /// <inheritdoc/>
    public string? Unprotect(string stored)
    {
        if (!IsProtected(stored))
            return stored;

        if (!OperatingSystem.IsWindows())
            return null;

        try
        {
            byte[] encrypted = Convert.FromBase64String(stored[Prefix.Length..]);
            return Encoding.UTF8.GetString(
                ProtectedData.Unprotect(encrypted, Purpose, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }
}
