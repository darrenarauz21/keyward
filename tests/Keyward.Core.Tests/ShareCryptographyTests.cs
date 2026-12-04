using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// The sharing primitives. A break here is silent: the file still writes, still
/// opens, and still looks right, while authenticating nobody.
/// </summary>
public sealed class ShareCryptographyTests
{
    private static readonly byte[] AliceSeed = MakeSeed(1);
    private static readonly byte[] BobSeed = MakeSeed(2);
    private static readonly byte[] MalorySeed = MakeSeed(3);

    private static byte[] MakeSeed(byte fill)
    {
        byte[] seed = new byte[32];
        Array.Fill(seed, fill);
        return seed;
    }

    // ------------------------------------------------------------------- identity

    [Fact]
    public void PublicKeys_AreDeterministicForASeed()
    {
        IdentityPublicKeys first = IdentityKeys.DerivePublicKeys(AliceSeed);
        IdentityPublicKeys second = IdentityKeys.DerivePublicKeys(AliceSeed);

        Assert.Equal(first.SigningKey, second.SigningKey);
        Assert.Equal(first.AgreementKey, second.AgreementKey);
    }

    [Fact]
    public void PublicKeys_DifferBetweenSeeds()
    {
        IdentityPublicKeys alice = IdentityKeys.DerivePublicKeys(AliceSeed);
        IdentityPublicKeys bob = IdentityKeys.DerivePublicKeys(BobSeed);

        Assert.NotEqual(alice.SigningKey, bob.SigningKey);
        Assert.NotEqual(alice.AgreementKey, bob.AgreementKey);
    }

    [Fact]
    public void SigningAndAgreementKeys_AreNotTheSameKey()
    {
        IdentityPublicKeys alice = IdentityKeys.DerivePublicKeys(AliceSeed);

        // Reusing one key pair for both jobs is a classic own goal; the labels in the
        // derivation are what keep them apart.
        Assert.NotEqual(alice.SigningKey, alice.AgreementKey);
    }

    [Fact]
    public void PublicKeys_AreUncompressedP256Points()
    {
        IdentityPublicKeys alice = IdentityKeys.DerivePublicKeys(AliceSeed);

        Assert.Equal(65, alice.SigningKey.Length);
        Assert.Equal(65, alice.AgreementKey.Length);
        Assert.Equal(0x04, alice.SigningKey[0]);
        Assert.Equal(0x04, alice.AgreementKey[0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    public void DerivePublicKeys_RejectsAWronglySizedSeed(int size) =>
        Assert.Throws<ArgumentException>(() => IdentityKeys.DerivePublicKeys(new byte[size]));

    // -------------------------------------------------------------------- sealing

    [Fact]
    public void Seal_ThenOpen_RoundTripsThePlaintext()
    {
        byte[] plaintext = "la contraseña del router"u8.ToArray();
        byte[] aad = "header"u8.ToArray();

        SealedMessage message = ShareCryptography.Seal(
            AliceSeed, IdentityKeys.DerivePublicKeys(BobSeed), plaintext, aad);

        Assert.Equal(plaintext, ShareCryptography.Open(BobSeed, message, aad));
    }

    [Fact]
    public void Seal_ProducesADifferentCiphertextEveryTime()
    {
        byte[] plaintext = "same secret"u8.ToArray();
        IdentityPublicKeys bob = IdentityKeys.DerivePublicKeys(BobSeed);

        SealedMessage first = ShareCryptography.Seal(AliceSeed, bob, plaintext, default);
        SealedMessage second = ShareCryptography.Seal(AliceSeed, bob, plaintext, default);

        // A fresh ephemeral key per message is what makes session rotation free.
        Assert.NotEqual(first.EphemeralKey, second.EphemeralKey);
        Assert.NotEqual(first.Ciphertext, second.Ciphertext);
    }

    [Fact]
    public void Open_RejectsTheWrongRecipient()
    {
        SealedMessage message = ShareCryptography.Seal(
            AliceSeed, IdentityKeys.DerivePublicKeys(BobSeed), "secret"u8, default);

        Assert.ThrowsAny<Exception>(() => ShareCryptography.Open(MalorySeed, message, default));
    }

    [Fact]
    public void Open_RejectsATamperedCiphertext()
    {
        SealedMessage message = ShareCryptography.Seal(
            AliceSeed, IdentityKeys.DerivePublicKeys(BobSeed), "secret"u8, default);

        message.Ciphertext[^1] ^= 0xFF;

        Assert.Throws<VaultIntegrityException>(() => ShareCryptography.Open(BobSeed, message, default));
    }

    [Fact]
    public void Open_RejectsAForgedSender()
    {
        SealedMessage genuine = ShareCryptography.Seal(
            AliceSeed, IdentityKeys.DerivePublicKeys(BobSeed), "secret"u8, default);

        // Malory claims the message is hers while leaving Alice's ciphertext intact.
        var forged = new SealedMessage
        {
            Sender = IdentityKeys.DerivePublicKeys(MalorySeed),
            EphemeralKey = genuine.EphemeralKey,
            Ciphertext = genuine.Ciphertext,
            Signature = genuine.Signature,
        };

        Assert.Throws<VaultIntegrityException>(() => ShareCryptography.Open(BobSeed, forged, default));
    }

    [Fact]
    public void Open_RejectsAMismatchedAssociatedData()
    {
        SealedMessage message = ShareCryptography.Seal(
            AliceSeed, IdentityKeys.DerivePublicKeys(BobSeed), "secret"u8, "header"u8);

        // The header of a .klshare file rides in the associated data, so editing it
        // has to break the message rather than pass unnoticed.
        Assert.Throws<VaultIntegrityException>(
            () => ShareCryptography.Open(BobSeed, message, "tampered"u8));
    }

    [Fact]
    public void Open_RejectsASwappedEphemeralKey()
    {
        IdentityPublicKeys bob = IdentityKeys.DerivePublicKeys(BobSeed);

        SealedMessage first = ShareCryptography.Seal(AliceSeed, bob, "one"u8, default);
        SealedMessage second = ShareCryptography.Seal(AliceSeed, bob, "two"u8, default);

        var spliced = new SealedMessage
        {
            Sender = first.Sender,
            EphemeralKey = second.EphemeralKey,
            Ciphertext = first.Ciphertext,
            Signature = first.Signature,
        };

        Assert.Throws<VaultIntegrityException>(() => ShareCryptography.Open(BobSeed, spliced, default));
    }

    // ---------------------------------------------------------------- fingerprint

    [Fact]
    public void PairFingerprint_IsTheSameFromBothSides()
    {
        IdentityPublicKeys alice = IdentityKeys.DerivePublicKeys(AliceSeed);
        IdentityPublicKeys bob = IdentityKeys.DerivePublicKeys(BobSeed);

        // Neither side has to know who counts as "first" for the numbers to match.
        Assert.Equal(
            ShareCryptography.PairFingerprint(alice, bob),
            ShareCryptography.PairFingerprint(bob, alice));
    }

    [Fact]
    public void PairFingerprint_ChangesWhenEitherIdentityChanges()
    {
        IdentityPublicKeys alice = IdentityKeys.DerivePublicKeys(AliceSeed);
        IdentityPublicKeys bob = IdentityKeys.DerivePublicKeys(BobSeed);
        IdentityPublicKeys malory = IdentityKeys.DerivePublicKeys(MalorySeed);

        // This is the whole point: someone in the middle cannot keep the digits.
        Assert.NotEqual(
            ShareCryptography.PairFingerprint(alice, bob),
            ShareCryptography.PairFingerprint(alice, malory));
    }

    [Fact]
    public void PairFingerprint_IsReadableAloud()
    {
        string fingerprint = ShareCryptography.PairFingerprint(
            IdentityKeys.DerivePublicKeys(AliceSeed),
            IdentityKeys.DerivePublicKeys(BobSeed));

        string[] groups = fingerprint.Split(' ');

        Assert.Equal(10, groups.Length);
        Assert.All(groups, group => Assert.Equal(5, group.Length));
        Assert.All(groups, group => Assert.True(group.All(char.IsAsciiDigit)));
    }
}
