using Keyward.Core.Cryptography;
using Keyward.Core.Models;
using Keyward.Core.Net;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// The digits shown on both screens when pairing over the network.
///
/// The property that matters is not that the code looks random: it is that someone
/// sitting in the middle cannot make both screens agree. These tests pin that down.
/// </summary>
public sealed class PairingCodeTests
{
    private static readonly IdentityPublicKeys Alice = IdentityKeys.DerivePublicKeys(Seed(1));
    private static readonly IdentityPublicKeys Bob = IdentityKeys.DerivePublicKeys(Seed(2));
    private static readonly IdentityPublicKeys Malory = IdentityKeys.DerivePublicKeys(Seed(3));

    private static readonly byte[] AliceEphemeral = Ephemeral(10);
    private static readonly byte[] BobEphemeral = Ephemeral(20);
    private static readonly byte[] MaloryEphemeral = Ephemeral(30);

    private static byte[] Seed(byte fill)
    {
        byte[] seed = new byte[32];
        Array.Fill(seed, fill);
        return seed;
    }

    private static byte[] Ephemeral(byte fill)
    {
        byte[] point = new byte[65];
        point[0] = 0x04;
        Array.Fill(point, fill, 1, 64);
        return point;
    }

    [Fact]
    public void BothSides_DeriveTheSameCode()
    {
        // Neither device knows which of them counts as "first", and it must not matter.
        Assert.Equal(
            PairingCode.Derive(Alice, AliceEphemeral, Bob, BobEphemeral),
            PairingCode.Derive(Bob, BobEphemeral, Alice, AliceEphemeral));
    }

    [Fact]
    public void ManInTheMiddle_CannotMakeBothScreensAgree()
    {
        // Malory pairs with each end separately, using a different ephemeral key with
        // each. Alice sees her exchange with Malory; Bob sees his.
        string aliceSees = PairingCode.Derive(Alice, AliceEphemeral, Malory, MaloryEphemeral);
        string bobSees = PairingCode.Derive(Bob, BobEphemeral, Malory, Ephemeral(31));

        Assert.NotEqual(aliceSees, bobSees);

        // And neither matches the code an honest Alice-Bob pairing would have shown.
        string honest = PairingCode.Derive(Alice, AliceEphemeral, Bob, BobEphemeral);
        Assert.NotEqual(honest, aliceSees);
        Assert.NotEqual(honest, bobSees);
    }

    [Fact]
    public void Code_ChangesWithTheEphemeralKey()
    {
        // A fresh ephemeral per attempt is what stops a recorded transcript being
        // replayed into a later pairing.
        Assert.NotEqual(
            PairingCode.Derive(Alice, AliceEphemeral, Bob, BobEphemeral),
            PairingCode.Derive(Alice, Ephemeral(11), Bob, BobEphemeral));
    }

    [Fact]
    public void Code_ChangesWithTheIdentity()
    {
        Assert.NotEqual(
            PairingCode.Derive(Alice, AliceEphemeral, Bob, BobEphemeral),
            PairingCode.Derive(Alice, AliceEphemeral, Malory, BobEphemeral));
    }

    [Fact]
    public void Code_IsEightDigits()
    {
        string code = PairingCode.Derive(Alice, AliceEphemeral, Bob, BobEphemeral);

        Assert.Equal(PairingCode.Digits, code.Length);
        Assert.True(code.All(char.IsAsciiDigit));
    }

    [Fact]
    public void Display_SplitsTheDigitsIntoTwoGroups()
    {
        string code = PairingCode.Derive(Alice, AliceEphemeral, Bob, BobEphemeral);

        Assert.Equal($"{code[..4]} {code[4..]}", PairingCode.ForDisplay(code));
    }

    [Theory]
    [InlineData("12345678", "12345678", true)]
    [InlineData("12345678", "1234 5678", true)]
    [InlineData("12345678", "1234-5678", true)]
    [InlineData("12345678", "12345679", false)]
    [InlineData("12345678", "1234567", false)]
    [InlineData("12345678", "", false)]
    [InlineData("12345678", null, false)]
    public void Matches_IgnoresHowTheUserTypedIt(string expected, string? typed, bool shouldMatch) =>
        Assert.Equal(shouldMatch, PairingCode.Matches(expected, typed));

    [Fact]
    public void Matches_RejectsLettersSmuggledIntoTheCode()
    {
        // Stripping non-digits must not be a way to sneak past a length check.
        Assert.False(PairingCode.Matches("12345678", "12345678abc9"));
    }
}
