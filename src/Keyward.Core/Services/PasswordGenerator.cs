using System.Text;
using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>Generates passwords and passphrases from the platform CSPRNG.</summary>
public sealed class PasswordGenerator : IPasswordGenerator
{
    private const string Lowercase = "abcdefghijkmnopqrstuvwxyz";
    private const string Uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%^&*()-_=+[]{};:,.?/";
    private const string AmbiguousLowercase = "l";
    private const string AmbiguousUppercase = "IO";
    private const string AmbiguousDigits = "01";

    public string Generate(PasswordGeneratorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        int length = Math.Clamp(
            options.Length,
            PasswordGeneratorOptions.MinimumLength,
            PasswordGeneratorOptions.MaximumLength);

        List<string> sets = BuildSets(options);
        if (sets.Count == 0)
        {
            throw new InvalidOperationException("At least one character set must be enabled.");
        }

        string alphabet = string.Concat(sets);
        var characters = new List<char>(length);

        if (options.RequireEveryEnabledSet)
        {
            foreach (string set in sets.Take(length))
            {
                characters.Add(set[SecureRandom.GetInt32(set.Length)]);
            }
        }

        while (characters.Count < length)
        {
            characters.Add(alphabet[SecureRandom.GetInt32(alphabet.Length)]);
        }

        SecureRandom.Shuffle(characters);
        return new string([.. characters]);
    }

    public string GeneratePassphrase(int wordCount, char separator, bool capitalize, bool includeNumber)
    {
        int count = Math.Clamp(wordCount, 3, 12);
        var builder = new StringBuilder();

        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                builder.Append(separator);
            }

            string word = WordList.Words[SecureRandom.GetInt32(WordList.Words.Count)];
            builder.Append(capitalize ? char.ToUpperInvariant(word[0]) + word[1..] : word);
        }

        if (includeNumber)
        {
            builder.Append(separator).Append(SecureRandom.GetInt32(9000) + 1000);
        }

        return builder.ToString();
    }

    private static List<string> BuildSets(PasswordGeneratorOptions options)
    {
        var sets = new List<string>(4);

        if (options.IncludeLowercase)
        {
            sets.Add(options.ExcludeAmbiguous ? Lowercase : Lowercase + AmbiguousLowercase);
        }

        if (options.IncludeUppercase)
        {
            sets.Add(options.ExcludeAmbiguous ? Uppercase : Uppercase + AmbiguousUppercase);
        }

        if (options.IncludeDigits)
        {
            sets.Add(options.ExcludeAmbiguous ? Digits : Digits + AmbiguousDigits);
        }

        if (options.IncludeSymbols)
        {
            sets.Add(Symbols);
        }

        return sets;
    }
}
