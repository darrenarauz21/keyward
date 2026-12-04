using System.Security.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.Core.Cryptography;

/// <summary>
/// Sealing a secret to one recipient and proving who sent it.
///
/// Per message: a fresh ephemeral P-256 key pair agrees with the recipient's
/// agreement key, HKDF turns the shared secret into an AES-256-GCM key, and the
/// sender signs the resulting ciphertext. Encrypt-then-sign, so the signature binds
/// the sender to this exact ciphertext rather than to a plaintext an attacker could
/// re-seal to someone else.
///
/// Because every message carries its own ephemeral key, rotating a session costs
/// nothing: there is no session to rotate.
/// </summary>
internal static class ShareCryptography
{
    private const string KeyAgreementLabel = "keyward.share.p256.v1";

    /// <summary>Bytes of the verification fingerprint before it is formatted for reading.</summary>
    private const int FingerprintBytes = 20;

    internal static SealedMessage Seal(
        ReadOnlySpan<byte> senderSeed,
        IdentityPublicKeys recipient,
        ReadOnlySpan<byte> plaintext,
        ReadOnlySpan<byte> associatedData)
    {
        ArgumentNullException.ThrowIfNull(recipient);

        using ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        using ECDiffieHellman recipientKey = ECDiffieHellman.Create(
            IdentityKeys.ImportPoint(recipient.AgreementKey));

        byte[] ephemeralPoint = ExportPoint(ephemeral);
        byte[] key = DeriveMessageKey(ephemeral, recipientKey, ephemeralPoint, recipient.AgreementKey);

        try
        {
            // The associated data travels with the ciphertext, so tampering with the
            // header of a .klshare file breaks decryption rather than being ignored.
            byte[] ciphertext = new AesGcmPayloadProtector().Encrypt(key, plaintext, associatedData);

            using ECDsa signing = IdentityKeys.CreateSigningKey(senderSeed);

            return new SealedMessage
            {
                Sender = IdentityKeys.DerivePublicKeys(senderSeed),
                EphemeralKey = ephemeralPoint,
                Ciphertext = ciphertext,
                Signature = signing.SignData(ciphertext, HashAlgorithmName.SHA256),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Opens a sealed message. The signature is checked before anything is decrypted,
    /// so a message from an unexpected sender is rejected without touching its contents.
    /// </summary>
    internal static byte[] Open(
        ReadOnlySpan<byte> recipientSeed,
        SealedMessage message,
        ReadOnlySpan<byte> associatedData)
    {
        ArgumentNullException.ThrowIfNull(message);

        using (ECDsa senderKey = ECDsa.Create(IdentityKeys.ImportPoint(message.Sender.SigningKey)))
        {
            if (!senderKey.VerifyData(message.Ciphertext, message.Signature, HashAlgorithmName.SHA256))
            {
                throw new VaultIntegrityException("The sender's signature does not match the message.");
            }
        }

        using ECDiffieHellman recipientKey = IdentityKeys.CreateAgreementKey(recipientSeed);
        using ECDiffieHellman ephemeral = ECDiffieHellman.Create(
            IdentityKeys.ImportPoint(message.EphemeralKey));

        byte[] recipientPoint = ExportPoint(recipientKey);
        byte[] key = DeriveMessageKey(recipientKey, ephemeral, message.EphemeralKey, recipientPoint);

        try
        {
            return new AesGcmPayloadProtector().Decrypt(key, message.Ciphertext, associatedData);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// The number two people read to each other to confirm no one sat in the middle.
    ///
    /// Derived from both identities and deliberately symmetric: the keys are sorted
    /// before hashing, so each side computes the same digits without having to agree
    /// on who is "first". Comparing it over the same channel used to exchange keys
    /// proves nothing, which is why it is meant to be read out of band.
    /// </summary>
    internal static string PairFingerprint(IdentityPublicKeys first, IdentityPublicKeys second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        byte[] a = Combine(first);
        byte[] b = Combine(second);

        (byte[] low, byte[] high) = a.AsSpan().SequenceCompareTo(b) <= 0 ? (a, b) : (b, a);

        byte[] digest = SHA256.HashData([.. low, .. high]);
        return Format(digest);
    }

    /// <summary>Fingerprint of a single identity, for showing someone their own.</summary>
    internal static string Fingerprint(IdentityPublicKeys identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return Format(SHA256.HashData(Combine(identity)));
    }

    private static byte[] Combine(IdentityPublicKeys identity) =>
        [.. identity.SigningKey, .. identity.AgreementKey];

    /// <summary>Groups of five digits, which is what makes them readable over a phone call.</summary>
    private static string Format(ReadOnlySpan<byte> digest)
    {
        var builder = new System.Text.StringBuilder(FingerprintBytes * 3);

        for (int i = 0; i < FingerprintBytes; i += 2)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            int group = ((digest[i] << 8) | digest[i + 1]) % 100000;
            builder.Append(group.ToString("D5", System.Globalization.CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static byte[] ExportPoint(ECDiffieHellman key)
    {
        ECParameters parameters = key.ExportParameters(includePrivateParameters: false);

        byte[] point = new byte[IdentityKeys.PublicKeySizeBytes];
        point[0] = 0x04;
        parameters.Q.X!.CopyTo(point, 1);
        parameters.Q.Y!.CopyTo(point, 33);
        return point;
    }

    /// <summary>
    /// Both sides must feed HKDF the same info, so the two public points always go in
    /// the same order: ephemeral first, then the recipient's long term key.
    /// </summary>
    private static byte[] DeriveMessageKey(
        ECDiffieHellman ownKey,
        ECDiffieHellman otherKey,
        ReadOnlySpan<byte> ephemeralPoint,
        ReadOnlySpan<byte> recipientPoint)
    {
        byte[] shared = ownKey.DeriveRawSecretAgreement(otherKey.PublicKey);

        try
        {
            byte[] info = new byte[KeyAgreementLabel.Length + ephemeralPoint.Length + recipientPoint.Length];
            int offset = System.Text.Encoding.ASCII.GetBytes(KeyAgreementLabel, info);
            ephemeralPoint.CopyTo(info.AsSpan(offset));
            recipientPoint.CopyTo(info.AsSpan(offset + ephemeralPoint.Length));

            return HKDF.DeriveKey(
                HashAlgorithmName.SHA256,
                ikm: shared,
                outputLength: CryptoConstants.KeySizeBytes,
                salt: default,
                info: info);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(shared);
        }
    }
}
