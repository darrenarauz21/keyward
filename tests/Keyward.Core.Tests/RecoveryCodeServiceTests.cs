using Keyward.Core.Cryptography;
using Keyward.Core.Models;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class RecoveryCodeServiceTests
{
    private readonly byte[] dataKey = SecureRandom.GetBytes(CryptoConstants.KeySizeBytes);
    private readonly FakeRecoveryCodeRepository repository = new();
    private readonly RecoveryCodeService service;

    public RecoveryCodeServiceTests() => service = new RecoveryCodeService(
        repository,
        new Pbkdf2KeyDerivationService(),
        new AesGcmPayloadProtector(),
        new FakeVaultSession(dataKey),
        new FixedClock(DateTimeOffset.UnixEpoch));

    [Fact]
    public async Task RegenerateAsync_IssuesTheExpectedNumberOfCodes()
    {
        RecoveryCodeSet codes = await service.RegenerateAsync();

        Assert.Equal(RecoveryCodeSet.CodeCount, codes.Codes.Count);
        Assert.Equal(RecoveryCodeSet.CodeCount, await service.CountRemainingAsync());
        Assert.Equal(codes.Codes.Count, codes.Codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task RedeemAsync_WithValidCode_ReturnsTheVaultKey()
    {
        RecoveryCodeSet codes = await service.RegenerateAsync();

        byte[]? recovered = await service.RedeemAsync(codes.Codes[2].AsMemory());

        Assert.NotNull(recovered);
        Assert.Equal(dataKey, recovered);
    }

    [Fact]
    public async Task RedeemAsync_IgnoresFormattingAndCase()
    {
        RecoveryCodeSet codes = await service.RegenerateAsync();
        string typed = codes.Codes[0].Replace("-", " ", StringComparison.Ordinal).ToLowerInvariant();

        byte[]? recovered = await service.RedeemAsync(typed.AsMemory());

        Assert.NotNull(recovered);
        Assert.Equal(dataKey, recovered);
    }

    [Fact]
    public async Task RedeemAsync_ConsumesTheCode()
    {
        RecoveryCodeSet codes = await service.RegenerateAsync();

        Assert.NotNull(await service.RedeemAsync(codes.Codes[0].AsMemory()));
        Assert.Equal(RecoveryCodeSet.CodeCount - 1, await service.CountRemainingAsync());
        Assert.Null(await service.RedeemAsync(codes.Codes[0].AsMemory()));
    }

    [Fact]
    public async Task RedeemAsync_WithUnknownCode_ReturnsNull()
    {
        await service.RegenerateAsync();

        Assert.Null(await service.RedeemAsync("AAAAA-BBBBB-CCCCC".AsMemory()));
    }

    [Fact]
    public async Task RedeemAsync_WithMalformedCode_ReturnsNull()
    {
        await service.RegenerateAsync();

        Assert.Null(await service.RedeemAsync("too-short".AsMemory()));
    }

    [Fact]
    public async Task RegenerateAsync_InvalidatesThePreviousSet()
    {
        RecoveryCodeSet first = await service.RegenerateAsync();
        await service.RegenerateAsync();

        Assert.Null(await service.RedeemAsync(first.Codes[0].AsMemory()));
    }
}
