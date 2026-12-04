namespace Keyward.Core.Cryptography;

/// <summary>Fixed cryptographic parameters. Changing any value requires a schema migration.</summary>
public static class CryptoConstants
{
    /// <summary>AES-256.</summary>
    public const int KeySizeBytes = 32;

    /// <summary>Recommended nonce size for AES-GCM.</summary>
    public const int NonceSizeBytes = 12;

    /// <summary>Full length GCM authentication tag.</summary>
    public const int TagSizeBytes = 16;

    public const int SaltSizeBytes = 32;

    /// <summary>PBKDF2-HMAC-SHA512 work factor for wrapping the data encryption key.</summary>
    public const int DefaultKdfIterations = 600_000;

    /// <summary>Lower work factor for archive passphrases, still above OWASP guidance.</summary>
    public const int BackupKdfIterations = 310_000;

    /// <summary>First byte of every sealed payload; lets the format evolve.</summary>
    public const byte PayloadFormatVersion = 1;

    /// <summary>Plaintext sealed with the data key to prove a successful unwrap.</summary>
    // Renamed to Keyward in 1.4.0, but this literal must NOT follow. It is a
    // cryptographic domain separator sealed into every vault written by 1.3.x and
    // earlier; changing it makes that data permanently undecryptable.
    public static ReadOnlySpan<byte> KeyCheckPlaintext => "KeyLocker.KeyCheck.v1"u8;
}
