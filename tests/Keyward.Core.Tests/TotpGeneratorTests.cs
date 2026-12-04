using Keyward.Core.Models;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// Verified against the reference vectors in RFC 6238, appendix B. A second factor
/// that produces plausible but wrong codes is worse than none: the user only finds
/// out when the service rejects them.
/// </summary>
public sealed class TotpGeneratorTests
{
    /// <summary>"12345678901234567890" in Base32, the RFC's SHA-1 key.</summary>
    private const string Sha1Seed = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    /// <summary>The same ASCII digits repeated to 32 bytes, for SHA-256.</summary>
    private const string Sha256Seed = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZA";

    /// <summary>Repeated to 64 bytes, for SHA-512.</summary>
    private const string Sha512Seed =
        "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQGEZDGNA";

    private readonly TotpGenerator generator = new();

    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1111111111L, "14050471")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    [InlineData(20000000000L, "65353130")]
    public void Rfc6238_sha1_vectors(long unixSeconds, string expected) =>
        Assert.Equal(expected, Generate(Sha1Seed, TotpAlgorithm.Sha1, unixSeconds));

    [Theory]
    [InlineData(59L, "46119246")]
    [InlineData(1111111109L, "68084774")]
    [InlineData(1234567890L, "91819424")]
    [InlineData(20000000000L, "77737706")]
    public void Rfc6238_sha256_vectors(long unixSeconds, string expected) =>
        Assert.Equal(expected, Generate(Sha256Seed, TotpAlgorithm.Sha256, unixSeconds));

    [Theory]
    [InlineData(59L, "90693936")]
    [InlineData(1111111109L, "25091201")]
    [InlineData(1234567890L, "93441116")]
    [InlineData(20000000000L, "47863826")]
    public void Rfc6238_sha512_vectors(long unixSeconds, string expected) =>
        Assert.Equal(expected, Generate(Sha512Seed, TotpAlgorithm.Sha512, unixSeconds));

    [Fact]
    public void Six_digit_code_is_the_tail_of_the_eight_digit_one()
    {
        string eight = Generate(Sha1Seed, TotpAlgorithm.Sha1, 59L);
        string six = Generate(Sha1Seed, TotpAlgorithm.Sha1, 59L, digits: 6);

        Assert.Equal(6, six.Length);
        Assert.Equal(eight[^6..], six);
    }

    [Fact]
    public void Code_is_stable_inside_its_window_and_changes_at_the_boundary()
    {
        string atStart = Generate(Sha1Seed, TotpAlgorithm.Sha1, 30L, digits: 6);
        string beforeEnd = Generate(Sha1Seed, TotpAlgorithm.Sha1, 59L, digits: 6);
        string afterEnd = Generate(Sha1Seed, TotpAlgorithm.Sha1, 60L, digits: 6);

        Assert.Equal(atStart, beforeEnd);
        Assert.NotEqual(beforeEnd, afterEnd);
    }

    [Theory]
    [InlineData(0L, 30)]
    [InlineData(1L, 29)]
    [InlineData(29L, 1)]
    [InlineData(30L, 30)]
    public void Countdown_follows_the_window(long unixSeconds, int expected)
    {
        Assert.True(TotpConfiguration.TryParse(Sha1Seed, out TotpConfiguration? configuration));

        Assert.Equal(
            expected,
            generator.SecondsRemaining(configuration!, DateTimeOffset.FromUnixTimeSeconds(unixSeconds)));
    }

    [Fact]
    public void A_configuration_without_a_secret_is_rejected() =>
        Assert.Throws<ArgumentException>(() =>
            generator.Generate(new TotpConfiguration(), DateTimeOffset.UnixEpoch));

    private string Generate(string seed, TotpAlgorithm algorithm, long unixSeconds, int digits = 8)
    {
        Assert.True(TotpConfiguration.TryParse(seed, out TotpConfiguration? parsed));

        var configuration = new TotpConfiguration
        {
            Secret = parsed!.Secret,
            Algorithm = algorithm,
            Digits = digits,
        };

        return generator.Generate(configuration, DateTimeOffset.FromUnixTimeSeconds(unixSeconds));
    }
}
