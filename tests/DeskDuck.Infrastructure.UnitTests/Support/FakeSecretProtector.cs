using DeskDuck.Infrastructure.Settings;

namespace DeskDuck.Infrastructure.UnitTests.Support;

/// <summary>
/// Makes "encryption" visible: "secret" becomes "locked:secret". It also works on Linux, where
/// there is no data protection.
/// </summary>
internal sealed class FakeSecretProtector : ISecretProtector
{
    public const string Prefix = "locked:";

    public bool IsAvailable { get; set; } = true;

    /// <summary>When set, secrets cannot be read, for example because they are from another computer.</summary>
    public bool IsForeign { get; set; }

    /// <summary>When set, encrypting fails with this error.</summary>
    public Exception? ProtectError { get; set; }

    public bool IsProtected(string stored) => stored.StartsWith(Prefix, StringComparison.Ordinal);

    public string Protect(string secret) => ProtectError is null ? Prefix + secret : throw ProtectError;

    public string? Unprotect(string stored)
    {
        if (!IsProtected(stored))
            return stored;

        return IsForeign ? null : stored[Prefix.Length..];
    }
}
