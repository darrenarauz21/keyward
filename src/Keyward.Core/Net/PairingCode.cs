using System.Security.Cryptography;
using Keyward.Core.Models;

namespace Keyward.Core.Net;

/// <summary>
/// The digits two people compare when pairing over the network.
///
/// The code is <b>derived from the exchange</b>, never invented by the user and never
/// sent over the wire. That distinction is the whole security argument:
///
/// - A secret typed by a user and transmitted could be captured by anyone on the LAN,
///   who would then be free to sit in the middle.
/// - A code derived from both identities and both ephemeral keys cannot be forced to
///   match on both sides by someone in the middle, because that someone necessarily
///   holds a different exchange with each end. Their two codes differ, and the
///   mismatch is what the user sees.
///
/// An attacker therefore gets one guess per pairing attempt, online, with a human
/// watching — not an offline search. Eight digits puts that at one in a hundred
/// million per try, which is the same bargain Bluetooth numeric comparison makes.
/// </summary>
internal static class PairingCode
{
    /// <summary>Long enough to make guessing hopeless, short enough to read out.</summary>
    internal const int Digits = 8;

    private const string Label = "keyward.lan.pairing.v1";

    /// <summary>
    /// Derives the code both ends must show. The inputs are sorted so the two devices
    /// agree without negotiating who counts as first, exactly like the pair
    /// fingerprint used for contacts.
    /// </summary>
    internal static string Derive(
        IdentityPublicKeys first,
        ReadOnlySpan<byte> firstEphemeral,
        IdentityPublicKeys second,
        ReadOnlySpan<byte> secondEphemeral)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        byte[] a = Combine(first, firstEphemeral);
        byte[] b = Combine(second, secondEphemeral);

        (byte[] low, byte[] high) = a.AsSpan().SequenceCompareTo(b) <= 0 ? (a, b) : (b, a);

        byte[] transcript = [.. System.Text.Encoding.ASCII.GetBytes(Label), .. low, .. high];
        byte[] digest = SHA256.HashData(transcript);

        return Format(digest);
    }

    /// <summary>
    /// Compares a typed code against the derived one without leaking where they first
    /// differ. The code is short-lived and public to both ends, but timing habits are
    /// cheap to keep and expensive to retrofit.
    /// </summary>
    internal static bool Matches(string expected, string? typed)
    {
        ArgumentNullException.ThrowIfNull(expected);

        if (typed is null)
        {
            return false;
        }

        // People type spaces and dashes because that is how the code is displayed.
        string cleaned = new([.. typed.Where(char.IsAsciiDigit)]);

        if (cleaned.Length != expected.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(expected),
            System.Text.Encoding.ASCII.GetBytes(cleaned));
    }

    /// <summary>Splits the digits into two groups, which is how people read them aloud.</summary>
    internal static string ForDisplay(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        return code.Length == Digits
            ? $"{code[..(Digits / 2)]} {code[(Digits / 2)..]}"
            : code;
    }

    private static byte[] Combine(IdentityPublicKeys identity, ReadOnlySpan<byte> ephemeral) =>
        [.. identity.SigningKey, .. identity.AgreementKey, .. ephemeral];

    /// <summary>
    /// Takes the digits from the digest without modulo bias: a 32 bit window reduced
    /// to 10^8 would favour low values slightly, so the window is rejected and the
    /// next one used when it falls in the biased tail.
    /// </summary>
    private static string Format(ReadOnlySpan<byte> digest)
    {
        const uint Modulus = 100_000_000;
        const uint Limit = uint.MaxValue - (uint.MaxValue % Modulus);

        for (int offset = 0; offset + 4 <= digest.Length; offset += 4)
        {
            uint window = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(digest[offset..]);

            if (window < Limit)
            {
                return (window % Modulus).ToString(
                    "D8",
                    System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        // Every window of a SHA-256 digest landing in the tail has probability well
        // below 2^-100; reaching here means the digest is not what it claims to be.
        throw new CryptographicException("No unbiased window was available in the digest.");
    }
}
