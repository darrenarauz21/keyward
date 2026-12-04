using System.Security.Cryptography;
using Keyward.Core.Models;

namespace Keyward.Core.Cryptography;

/// <summary>
/// Turns a 32 byte identity seed into the two P-256 key pairs an identity is made of:
/// one for signing, one for key agreement.
///
/// P-256 because .NET ships it. Ed25519 and X25519 would be the natural choice, but
/// .NET 10 has neither a type for them nor a usable named curve, and pulling in a
/// cryptography dependency for this does not pay for itself.
///
/// The seed is the only thing stored. Deriving both key pairs from it means a single
/// 32 byte secret under the vault key is the whole identity: back that up and the
/// identity survives; lose it and it is gone, which is the intended blast radius.
/// </summary>
internal static class IdentityKeys
{
    internal const int SeedSizeBytes = 32;

    /// <summary>Uncompressed SEC1 point: the 0x04 marker plus two 32 byte coordinates.</summary>
    internal const int PublicKeySizeBytes = 65;

    private const string SigningLabel = "keyward.identity.p256.sign.v1";
    private const string AgreementLabel = "keyward.identity.p256.agree.v1";

    /// <summary>
    /// Order of the P-256 group. A private scalar has to land in [1, n-1], so a
    /// derived candidate outside that range is rejected and the counter moves on.
    /// </summary>
    private static ReadOnlySpan<byte> GroupOrder =>
    [
        0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        0xBC, 0xE6, 0xFA, 0xAD, 0xA7, 0x17, 0x9E, 0x84,
        0xF3, 0xB9, 0xCA, 0xC2, 0xFC, 0x63, 0x25, 0x51,
    ];

    internal static ECDsa CreateSigningKey(ReadOnlySpan<byte> seed) =>
        ECDsa.Create(DeriveParameters(seed, SigningLabel));

    internal static ECDiffieHellman CreateAgreementKey(ReadOnlySpan<byte> seed) =>
        ECDiffieHellman.Create(DeriveParameters(seed, AgreementLabel));

    internal static IdentityPublicKeys DerivePublicKeys(ReadOnlySpan<byte> seed)
    {
        using ECDsa signing = CreateSigningKey(seed);
        using ECDiffieHellman agreement = CreateAgreementKey(seed);

        return new IdentityPublicKeys
        {
            SigningKey = ExportPoint(signing.ExportParameters(includePrivateParameters: false)),
            AgreementKey = ExportPoint(agreement.ExportParameters(includePrivateParameters: false)),
        };
    }

    /// <summary>Rebuilds a public key for verification or agreement from its 65 byte form.</summary>
    internal static ECParameters ImportPoint(ReadOnlySpan<byte> point)
    {
        if (point.Length != PublicKeySizeBytes || point[0] != 0x04)
        {
            throw new ArgumentException("Expected an uncompressed P-256 point.", nameof(point));
        }

        return new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint
            {
                X = point.Slice(1, 32).ToArray(),
                Y = point.Slice(33, 32).ToArray(),
            },
        };
    }

    private static byte[] ExportPoint(ECParameters parameters)
    {
        byte[] point = new byte[PublicKeySizeBytes];
        point[0] = 0x04;
        parameters.Q.X!.CopyTo(point, 1);
        parameters.Q.Y!.CopyTo(point, 33);
        return point;
    }

    /// <summary>
    /// FIPS 186-4 B.4.2 candidate testing: derive 32 bytes, accept them as the private
    /// scalar when they fall inside the group order, otherwise bump the counter and
    /// try again. Rejection keeps the result uniform, which reducing modulo n would not.
    /// </summary>
    private static ECParameters DeriveParameters(ReadOnlySpan<byte> seed, string label)
    {
        if (seed.Length != SeedSizeBytes)
        {
            throw new ArgumentException($"The identity seed must be {SeedSizeBytes} bytes.", nameof(seed));
        }

        Span<byte> info = stackalloc byte[label.Length + 1];
        System.Text.Encoding.ASCII.GetBytes(label, info);

        for (byte counter = 0; counter < byte.MaxValue; counter++)
        {
            info[^1] = counter;

            byte[] candidate = new byte[32];
            HKDF.DeriveKey(HashAlgorithmName.SHA256, seed, candidate, salt: default, info: info);

            if (IsValidScalar(candidate))
            {
                // D alone is enough: .NET computes the public point from it.
                return new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = candidate };
            }

            CryptographicOperations.ZeroMemory(candidate);
        }

        // Each round rejects with probability far below 2^-32; exhausting the counter
        // means the derivation itself is broken, not that we were unlucky.
        throw new CryptographicException("No valid P-256 scalar could be derived from the seed.");
    }

    private static bool IsValidScalar(ReadOnlySpan<byte> candidate)
    {
        bool allZero = true;
        foreach (byte b in candidate)
        {
            if (b != 0)
            {
                allZero = false;
                break;
            }
        }

        // Constant time is not a concern here: the candidate is derived from a secret
        // but the comparison result is public, and a rejected value is discarded.
        return !allZero && candidate.SequenceCompareTo(GroupOrder) < 0;
    }
}
