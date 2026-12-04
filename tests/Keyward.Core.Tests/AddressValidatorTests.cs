using Keyward.Core.Validation;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class AddressValidatorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void IsValid_AcceptsEmptyAddress(string? address) =>
        Assert.True(AddressValidator.IsValid(address));

    [Theory]
    // The shapes that used to be rejected.
    [InlineData("aws.services-44363m.com")]
    [InlineData("services-44363m.com")]
    [InlineData("intranet")]
    [InlineData("servidor01")]
    [InlineData("mi_servidor.local")]
    [InlineData("192.168.1.50")]
    [InlineData("192.168.1.50:8080")]
    [InlineData("10.0.0.1/admin/login")]
    [InlineData("[2001:db8::1]")]
    [InlineData("[2001:db8::1]:443")]
    [InlineData("panel.empresa.com.pa:8443/admin?tab=keys")]
    [InlineData("example.com.")]
    // And the ones that already worked.
    [InlineData("https://example.com")]
    [InlineData("http://192.168.1.1:8080/setup")]
    [InlineData("ssh://user@10.0.0.4:22")]
    [InlineData("sftp://files.example.com")]
    [InlineData("mailto:soporte@example.com")]
    public void IsValid_AcceptsRealWorldAddresses(string address) =>
        Assert.True(AddressValidator.IsValid(address), address);

    [Theory]
    [InlineData("no vale")]
    [InlineData("http://")]
    [InlineData("-empieza-con-guion.com")]
    [InlineData("termina-con-guion-.com")]
    [InlineData("example.com:0")]
    [InlineData("example.com:99999")]
    [InlineData("example.com:abc")]
    [InlineData("[no-es-ipv6]")]
    [InlineData("gopher://example.com")]
    [InlineData("exa mple.com")]
    public void IsValid_RejectsMalformedAddresses(string address) =>
        Assert.False(AddressValidator.IsValid(address), address);

    [Fact]
    public void IsValid_RejectsOverlyLongAddress() =>
        Assert.False(AddressValidator.IsValid(new string('a', AddressValidator.MaximumLength + 1)));

    [Theory]
    [InlineData("aws.services-44363m.com", "https://aws.services-44363m.com")]
    [InlineData("192.168.1.50:8080", "https://192.168.1.50:8080")]
    [InlineData("  example.com  ", "https://example.com")]
    public void NormalizeForBrowsing_AddsSchemeWhenMissing(string address, string expected) =>
        Assert.Equal(expected, AddressValidator.NormalizeForBrowsing(address));

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("ssh://user@10.0.0.4:22")]
    public void NormalizeForBrowsing_KeepsExistingScheme(string address) =>
        Assert.Equal(address, AddressValidator.NormalizeForBrowsing(address));

    [Theory]
    [InlineData("")]
    [InlineData("no vale")]
    public void NormalizeForBrowsing_ReturnsNullWhenNotUsable(string address) =>
        Assert.Null(AddressValidator.NormalizeForBrowsing(address));
}
