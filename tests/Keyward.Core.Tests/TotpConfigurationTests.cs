using Keyward.Core.Models;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// What the user pastes into the TOTP field comes from somewhere else entirely: a QR
/// code, a support page, a chat message. It is external input and is treated as such.
/// </summary>
public sealed class TotpConfigurationTests
{
    private const string Seed = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    [Theory]
    [InlineData("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ")]
    [InlineData("gezdgnbvgy3tqojqgezdgnbvgy3tqojq")]
    [InlineData("GEZD GNBV GY3T QOJQ GEZD GNBV GY3T QOJQ")]
    [InlineData("GEZD-GNBV-GY3T-QOJQ-GEZD-GNBV-GY3T-QOJQ")]
    [InlineData("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ====")]
    public void Seed_is_accepted_however_the_service_printed_it(string value)
    {
        Assert.True(TotpConfiguration.TryParse(value, out TotpConfiguration? configuration));
        Assert.Equal(20, configuration!.Secret.Length);
        Assert.Equal(TotpAlgorithm.Sha1, configuration.Algorithm);
        Assert.Equal(TotpConfiguration.DefaultDigits, configuration.Digits);
        Assert.Equal(TotpConfiguration.DefaultPeriodSeconds, configuration.PeriodSeconds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("not base 32!")]
    [InlineData("12345678")]
    [InlineData("otpauth://hotp/Acme?secret=GEZDGNBVGY3TQOJQ")]
    [InlineData("otpauth://totp/Acme")]
    [InlineData("otpauth://totp/Acme?secret=")]
    [InlineData("otpauth://totp/Acme?secret=GEZDGNBVGY3TQOJQ&digits=9")]
    [InlineData("otpauth://totp/Acme?secret=GEZDGNBVGY3TQOJQ&period=0")]
    [InlineData("otpauth://totp/Acme?secret=GEZDGNBVGY3TQOJQ&algorithm=MD5")]
    public void Anything_unusable_is_rejected_rather_than_guessed(string? value)
    {
        Assert.False(TotpConfiguration.TryParse(value, out TotpConfiguration? configuration));
        Assert.Null(configuration);
    }

    [Fact]
    public void Input_beyond_the_length_limit_is_rejected() =>
        Assert.False(TotpConfiguration.TryParse(
            new string('A', TotpConfiguration.MaximumInputLength + 1),
            out _));

    [Fact]
    public void Uri_carries_algorithm_digits_and_period()
    {
        const string uri = "otpauth://totp/Acme:ana%40acme.com"
            + "?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=Acme&algorithm=SHA256&digits=8&period=60";

        Assert.True(TotpConfiguration.TryParse(uri, out TotpConfiguration? configuration));

        Assert.Equal(TotpAlgorithm.Sha256, configuration!.Algorithm);
        Assert.Equal(8, configuration.Digits);
        Assert.Equal(60, configuration.PeriodSeconds);
        Assert.Equal("Acme", configuration.Issuer);
        Assert.Equal("ana@acme.com", configuration.Account);
    }

    [Fact]
    public void Label_without_an_issuer_is_read_as_the_account_alone()
    {
        Assert.True(TotpConfiguration.TryParse(
            $"otpauth://totp/ana%40acme.com?secret={Seed}",
            out TotpConfiguration? configuration));

        Assert.Equal(string.Empty, configuration!.Issuer);
        Assert.Equal("ana@acme.com", configuration.Account);
    }

    [Fact]
    public void Explicit_issuer_wins_over_the_label()
    {
        Assert.True(TotpConfiguration.TryParse(
            $"otpauth://totp/Old:ana?secret={Seed}&issuer=New",
            out TotpConfiguration? configuration));

        Assert.Equal("New", configuration!.Issuer);
    }

    [Fact]
    public void Uri_without_optional_parameters_falls_back_to_the_defaults()
    {
        Assert.True(TotpConfiguration.TryParse(
            $"otpauth://totp/Acme:ana?secret={Seed}",
            out TotpConfiguration? configuration));

        Assert.Equal(TotpAlgorithm.Sha1, configuration!.Algorithm);
        Assert.Equal(TotpConfiguration.DefaultDigits, configuration.Digits);
        Assert.Equal(TotpConfiguration.DefaultPeriodSeconds, configuration.PeriodSeconds);
    }
}
