using System.Security.Cryptography;
using Keyward.Core.Abstractions;

namespace Keyward.Core.Cryptography;

/// <summary>
/// Seals the data encryption key with DPAPI under the current user scope, using
/// key material derived from the Windows account password as optional entropy.
/// Opening the blob therefore requires both the Windows profile and the password.
/// </summary>
public sealed class DpapiKeyProtector : IKeyProtector
{
    public byte[] Protect(ReadOnlySpan<byte> plaintextKey, ReadOnlySpan<byte> entropy) =>
        ProtectedData.Protect(plaintextKey.ToArray(), entropy.ToArray(), DataProtectionScope.CurrentUser);

    public byte[]? TryUnprotect(byte[] protectedKey, ReadOnlySpan<byte> entropy)
    {
        ArgumentNullException.ThrowIfNull(protectedKey);

        try
        {
            return ProtectedData.Unprotect(protectedKey, entropy.ToArray(), DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            // Wrong entropy, different user profile or a corrupted blob.
            return null;
        }
    }
}
