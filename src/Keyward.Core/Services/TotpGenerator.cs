using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <inheritdoc />
public sealed class TotpGenerator : ITotpGenerator
{
    /// <inheritdoc />
    public string Generate(TotpConfiguration configuration, DateTimeOffset timestamp)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (configuration.Secret.Length == 0)
        {
            throw new ArgumentException("The configuration carries no secret.", nameof(configuration));
        }

        long counter = CounterFor(configuration, timestamp);

        Span<byte> message = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(message, counter);

        Span<byte> hash = stackalloc byte[64];
        int written = ComputeHash(configuration.Algorithm, configuration.Secret, message, hash);

        // RFC 4226 dynamic truncation: the low nibble of the last byte picks the offset.
        int offset = hash[written - 1] & 0x0F;

        int binary = ((hash[offset] & 0x7F) << 24)
            | ((hash[offset + 1] & 0xFF) << 16)
            | ((hash[offset + 2] & 0xFF) << 8)
            | (hash[offset + 3] & 0xFF);

        int modulus = (int)Math.Pow(10, configuration.Digits);

        return (binary % modulus)
            .ToString(CultureInfo.InvariantCulture)
            .PadLeft(configuration.Digits, '0');
    }

    /// <inheritdoc />
    public int SecondsRemaining(TotpConfiguration configuration, DateTimeOffset timestamp)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        int period = Math.Max(configuration.PeriodSeconds, 1);
        long elapsed = timestamp.ToUnixTimeSeconds() % period;

        return (int)(period - elapsed);
    }

    private static long CounterFor(TotpConfiguration configuration, DateTimeOffset timestamp) =>
        timestamp.ToUnixTimeSeconds() / Math.Max(configuration.PeriodSeconds, 1);

    private static int ComputeHash(
        TotpAlgorithm algorithm,
        byte[] key,
        ReadOnlySpan<byte> message,
        Span<byte> destination) => algorithm switch
        {
            TotpAlgorithm.Sha256 => HMACSHA256.HashData(key, message, destination),
            TotpAlgorithm.Sha512 => HMACSHA512.HashData(key, message, destination),
            _ => HMACSHA1.HashData(key, message, destination),
        };
}
