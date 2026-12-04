using System.Security.Cryptography;
using Keyward.Core.Abstractions;
using Keyward.Core.Exceptions;

namespace Keyward.Core.Cryptography;

/// <summary>
/// AES-256-GCM sealing. Layout: [version:1][nonce:12][ciphertext:n][tag:16].
/// The associated data binds a payload to the record it belongs to, so a blob
/// cannot be moved between rows without detection.
/// </summary>
public sealed class AesGcmPayloadProtector : IPayloadProtector
{
    private const int HeaderSize = 1 + CryptoConstants.NonceSizeBytes;

    public byte[] Encrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData)
    {
        EnsureKeySize(key);

        byte[] payload = new byte[HeaderSize + plaintext.Length + CryptoConstants.TagSizeBytes];
        payload[0] = CryptoConstants.PayloadFormatVersion;

        Span<byte> nonce = payload.AsSpan(1, CryptoConstants.NonceSizeBytes);
        RandomNumberGenerator.Fill(nonce);

        Span<byte> ciphertext = payload.AsSpan(HeaderSize, plaintext.Length);
        Span<byte> tag = payload.AsSpan(HeaderSize + plaintext.Length, CryptoConstants.TagSizeBytes);

        using var aes = new AesGcm(key, CryptoConstants.TagSizeBytes);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);

        return payload;
    }

    public byte[] Decrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> payload, ReadOnlySpan<byte> associatedData)
    {
        EnsureKeySize(key);

        if (payload.Length < HeaderSize + CryptoConstants.TagSizeBytes)
        {
            throw new VaultIntegrityException("The stored payload is truncated.");
        }

        if (payload[0] != CryptoConstants.PayloadFormatVersion)
        {
            throw new VaultIntegrityException($"Unsupported payload format version {payload[0]}.");
        }

        ReadOnlySpan<byte> nonce = payload.Slice(1, CryptoConstants.NonceSizeBytes);
        int ciphertextLength = payload.Length - HeaderSize - CryptoConstants.TagSizeBytes;
        ReadOnlySpan<byte> ciphertext = payload.Slice(HeaderSize, ciphertextLength);
        ReadOnlySpan<byte> tag = payload.Slice(HeaderSize + ciphertextLength, CryptoConstants.TagSizeBytes);

        byte[] plaintext = new byte[ciphertextLength];
        try
        {
            using var aes = new AesGcm(key, CryptoConstants.TagSizeBytes);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
        }
        catch (CryptographicException ex)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new VaultIntegrityException("The stored payload failed authentication.", ex);
        }

        return plaintext;
    }

    private static void EnsureKeySize(ReadOnlySpan<byte> key)
    {
        if (key.Length != CryptoConstants.KeySizeBytes)
        {
            throw new ArgumentException("The data encryption key must be 256 bits.", nameof(key));
        }
    }
}
