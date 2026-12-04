using Keyward.Core.Models;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class ApiKeyGeneratorTests
{
    private readonly ApiKeyGenerator generator = new();

    [Theory]
    [InlineData(ApiKeyFormat.Hex)]
    [InlineData(ApiKeyFormat.Base64Url)]
    [InlineData(ApiKeyFormat.Base32)]
    public void Generate_ProducesDistinctKeys(ApiKeyFormat format)
    {
        var options = new ApiKeyGeneratorOptions { Format = format };

        var produced = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 100; i++)
        {
            produced.Add(generator.Generate(options));
        }

        Assert.Equal(100, produced.Count);
    }

    [Fact]
    public void Generate_KeepsThePrefixVerbatim()
    {
        string key = generator.Generate(new ApiKeyGeneratorOptions { Prefix = "sk_live_" });

        Assert.StartsWith("sk_live_", key, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_HexUsesTwoCharactersPerByte()
    {
        var options = new ApiKeyGeneratorOptions { EntropyBytes = 32, Format = ApiKeyFormat.Hex };

        string key = generator.Generate(options);

        Assert.Equal(64, key.Length);
        Assert.All(key, character => Assert.True(Uri.IsHexDigit(character)));
    }

    [Fact]
    public void Generate_Base64UrlAvoidsCharactersThatBreakUrls()
    {
        string key = generator.Generate(new ApiKeyGeneratorOptions { Format = ApiKeyFormat.Base64Url });

        Assert.DoesNotContain('+', key);
        Assert.DoesNotContain('/', key);
        Assert.DoesNotContain('=', key);
    }

    [Fact]
    public void Generate_Base32AvoidsLookAlikeCharacters()
    {
        var options = new ApiKeyGeneratorOptions { EntropyBytes = 64, Format = ApiKeyFormat.Base32 };

        string key = generator.Generate(options);

        Assert.DoesNotContain('I', key);
        Assert.DoesNotContain('L', key);
        Assert.DoesNotContain('O', key);
        Assert.DoesNotContain('U', key);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4096)]
    public void Generate_ClampsEntropyToPolicyBounds(int requested)
    {
        var options = new ApiKeyGeneratorOptions { EntropyBytes = requested, Format = ApiKeyFormat.Hex };

        string key = generator.Generate(options);
        int bytes = key.Length / 2;

        Assert.InRange(
            bytes,
            ApiKeyGeneratorOptions.MinimumEntropyBytes,
            ApiKeyGeneratorOptions.MaximumEntropyBytes);
    }

    [Fact]
    public void Generate_TruncatesAnOverlongPrefix()
    {
        var options = new ApiKeyGeneratorOptions
        {
            Prefix = new string('p', ApiKeyGeneratorOptions.MaximumPrefixLength + 20),
            Format = ApiKeyFormat.Hex,
            EntropyBytes = 16,
        };

        string key = generator.Generate(options);

        Assert.Equal(ApiKeyGeneratorOptions.MaximumPrefixLength + 32, key.Length);
    }
}
