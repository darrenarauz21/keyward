using Keyward.Core.Models;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class PasswordGeneratorTests
{
    private readonly PasswordGenerator generator = new();

    [Theory]
    [InlineData(8)]
    [InlineData(20)]
    [InlineData(128)]
    public void Generate_ProducesRequestedLength(int length)
    {
        string password = generator.Generate(new PasswordGeneratorOptions { Length = length });

        Assert.Equal(length, password.Length);
    }

    [Fact]
    public void Generate_ClampsLengthToPolicyBounds()
    {
        string password = generator.Generate(new PasswordGeneratorOptions { Length = 5000 });

        Assert.Equal(PasswordGeneratorOptions.MaximumLength, password.Length);
    }

    [Fact]
    public void Generate_WithDigitsOnly_ProducesDigitsOnly()
    {
        var options = new PasswordGeneratorOptions
        {
            Length = 24,
            IncludeLowercase = false,
            IncludeUppercase = false,
            IncludeSymbols = false,
            IncludeDigits = true,
        };

        string password = generator.Generate(options);

        Assert.All(password, character => Assert.True(char.IsDigit(character)));
    }

    [Fact]
    public void Generate_ExcludingAmbiguous_OmitsLookAlikeCharacters()
    {
        var options = new PasswordGeneratorOptions { Length = 128, ExcludeAmbiguous = true };

        string password = generator.Generate(options);

        Assert.DoesNotContain('l', password);
        Assert.DoesNotContain('I', password);
        Assert.DoesNotContain('O', password);
        Assert.DoesNotContain('0', password);
        Assert.DoesNotContain('1', password);
    }

    [Fact]
    public void Generate_RequiringEverySet_IncludesOneOfEach()
    {
        var options = new PasswordGeneratorOptions { Length = 12, RequireEveryEnabledSet = true };

        for (int attempt = 0; attempt < 25; attempt++)
        {
            string password = generator.Generate(options);

            Assert.Contains(password, character => char.IsLower(character));
            Assert.Contains(password, character => char.IsUpper(character));
            Assert.Contains(password, character => char.IsDigit(character));
            Assert.Contains(password, character => !char.IsLetterOrDigit(character));
        }
    }

    [Fact]
    public void Generate_WithNoCharacterSet_Throws()
    {
        var options = new PasswordGeneratorOptions
        {
            IncludeLowercase = false,
            IncludeUppercase = false,
            IncludeDigits = false,
            IncludeSymbols = false,
        };

        Assert.Throws<InvalidOperationException>(() => generator.Generate(options));
    }

    [Fact]
    public void Generate_ProducesDistinctResults()
    {
        var options = new PasswordGeneratorOptions { Length = 24 };

        var produced = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 100; i++)
        {
            produced.Add(generator.Generate(options));
        }

        Assert.Equal(100, produced.Count);
    }

    [Fact]
    public void GeneratePassphrase_UsesRequestedWordCountAndSeparator()
    {
        string passphrase = generator.GeneratePassphrase(5, '-', capitalize: true, includeNumber: false);

        Assert.Equal(5, passphrase.Split('-').Length);
        Assert.All(passphrase.Split('-'), word => Assert.True(char.IsUpper(word[0])));
    }

    [Fact]
    public void GeneratePassphrase_WithNumber_AppendsTrailingDigits()
    {
        string passphrase = generator.GeneratePassphrase(4, '-', capitalize: false, includeNumber: true);
        string[] parts = passphrase.Split('-');

        Assert.Equal(5, parts.Length);
        Assert.True(int.TryParse(parts[^1], out _));
    }
}
