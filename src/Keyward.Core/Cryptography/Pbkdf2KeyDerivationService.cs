using System.Security.Cryptography;
using Keyward.Core.Abstractions;

namespace Keyward.Core.Cryptography;

/// <summary>PBKDF2-HMAC-SHA512 derivation. Available on every supported Windows build without extra dependencies.</summary>
public sealed class Pbkdf2KeyDerivationService : IKeyDerivationService
{
    public int DefaultIterations => CryptoConstants.DefaultKdfIterations;

    public byte[] Derive(ReadOnlySpan<char> password, ReadOnlySpan<byte> salt, int iterations, int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);

        if (salt.Length < CryptoConstants.SaltSizeBytes)
        {
            throw new ArgumentException("Salt is shorter than the required size.", nameof(salt));
        }

        return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA512, length);
    }
}
