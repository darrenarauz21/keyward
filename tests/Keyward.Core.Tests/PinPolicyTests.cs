using Keyward.Core.Models;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class PinPolicyTests
{
    [Theory]
    [InlineData("492071")]
    [InlineData("k7Qm2xR9")]
    [InlineData("un-pin-bastante-largo-2026")]
    public void IsAcceptable_AcceptsReasonablePins(string pin) =>
        Assert.True(PinPolicy.IsAcceptable(pin));

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("111111")]
    [InlineData("123456")]
    [InlineData("987654")]
    [InlineData("aaaaaaaa")]
    public void IsAcceptable_RejectsTrivialPins(string pin) =>
        Assert.False(PinPolicy.IsAcceptable(pin));

    [Fact]
    public void IsAcceptable_RejectsOverlyLongPins() =>
        Assert.False(PinPolicy.IsAcceptable(new string('x', PinPolicy.MaximumLength + 1)));
}
