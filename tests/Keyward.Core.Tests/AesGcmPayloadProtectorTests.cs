using System.Text;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class AesGcmPayloadProtectorTests
{
    private static readonly byte[] Key = SecureRandom.GetBytes(CryptoConstants.KeySizeBytes);
    private static readonly byte[] AssociatedData = Encoding.UTF8.GetBytes("keyward.test");

    private readonly AesGcmPayloadProtector protector = new();

    [Fact]
    public void Encrypt_ThenDecrypt_ReturnsOriginalPlaintext()
    {
        byte[] plaintext = Encoding.UTF8.GetBytes("correct horse battery staple");

        byte[] payload = protector.Encrypt(Key, plaintext, AssociatedData);
        byte[] roundTripped = protector.Decrypt(Key, payload, AssociatedData);

        Assert.Equal(plaintext, roundTripped);
    }

    [Fact]
    public void Encrypt_UsesFreshNonce_ForIdenticalInput()
    {
        byte[] plaintext = Encoding.UTF8.GetBytes("same input");

        byte[] first = protector.Encrypt(Key, plaintext, AssociatedData);
        byte[] second = protector.Encrypt(Key, plaintext, AssociatedData);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Decrypt_WithTamperedCiphertext_Throws()
    {
        byte[] payload = protector.Encrypt(Key, Encoding.UTF8.GetBytes("secret"), AssociatedData);
        payload[^1] ^= 0xFF;

        Assert.Throws<VaultIntegrityException>(() => protector.Decrypt(Key, payload, AssociatedData));
    }

    [Fact]
    public void Decrypt_WithDifferentAssociatedData_Throws()
    {
        byte[] payload = protector.Encrypt(Key, Encoding.UTF8.GetBytes("secret"), AssociatedData);
        byte[] otherContext = Encoding.UTF8.GetBytes("keyward.other");

        Assert.Throws<VaultIntegrityException>(() => protector.Decrypt(Key, payload, otherContext));
    }

    [Fact]
    public void Decrypt_WithTruncatedPayload_Throws()
    {
        byte[] payload = protector.Encrypt(Key, Encoding.UTF8.GetBytes("secret"), AssociatedData);

        Assert.Throws<VaultIntegrityException>(
            () => protector.Decrypt(Key, payload.AsSpan(0, 5).ToArray(), AssociatedData));
    }

    [Fact]
    public void Encrypt_WithWrongKeySize_Throws()
    {
        byte[] shortKey = new byte[16];

        Assert.Throws<ArgumentException>(
            () => protector.Encrypt(shortKey, Encoding.UTF8.GetBytes("secret"), AssociatedData));
    }
}
