using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Heuristic strength estimate based on effective alphabet size, length and a
/// small set of structural penalties. It is guidance for the user, not a
/// substitute for a breach database.
/// </summary>
public sealed class PasswordStrengthEvaluator : IPasswordStrengthEvaluator
{
    private static readonly string[] CommonPatterns =
    [
        "password", "qwerty", "asdf", "1234", "abcd", "letmein", "admin",
        "welcome", "iloveyou", "monkey", "dragon", "master", "contrasena",
    ];

    public PasswordStrengthResult Evaluate(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return PasswordStrengthResult.Empty;
        }

        var weaknesses = new List<PasswordWeakness>();
        int alphabetSize = EstimateAlphabetSize(password, out int setCount);
        double entropy = password.Length * Math.Log2(Math.Max(alphabetSize, 2));

        if (password.Length < 12)
        {
            weaknesses.Add(PasswordWeakness.TooShort);
            entropy *= 0.75;
        }

        if (setCount == 1)
        {
            weaknesses.Add(PasswordWeakness.SingleCharacterSet);
            entropy *= 0.8;
        }

        if (HasLongRun(password))
        {
            weaknesses.Add(PasswordWeakness.RepeatedCharacters);
            entropy *= 0.7;
        }

        if (HasSequence(password))
        {
            weaknesses.Add(PasswordWeakness.SequentialCharacters);
            entropy *= 0.7;
        }

        if (ContainsCommonPattern(password))
        {
            weaknesses.Add(PasswordWeakness.CommonPattern);
            entropy *= 0.45;
        }

        return new PasswordStrengthResult(ToLevel(entropy), Math.Round(entropy, 1), weaknesses);
    }

    private static PasswordStrengthLevel ToLevel(double entropy) => entropy switch
    {
        < 28 => PasswordStrengthLevel.VeryWeak,
        < 44 => PasswordStrengthLevel.Weak,
        < 64 => PasswordStrengthLevel.Fair,
        < 90 => PasswordStrengthLevel.Strong,
        _ => PasswordStrengthLevel.VeryStrong,
    };

    private static int EstimateAlphabetSize(string password, out int setCount)
    {
        bool lower = false, upper = false, digit = false, symbol = false, nonAscii = false;

        foreach (char c in password)
        {
            if (char.IsLower(c))
            {
                lower = true;
            }
            else if (char.IsUpper(c))
            {
                upper = true;
            }
            else if (char.IsDigit(c))
            {
                digit = true;
            }
            else if (c < 128)
            {
                symbol = true;
            }
            else
            {
                nonAscii = true;
            }
        }

        setCount = new[] { lower, upper, digit, symbol, nonAscii }.Count(x => x);

        int size = 0;
        size += lower ? 26 : 0;
        size += upper ? 26 : 0;
        size += digit ? 10 : 0;
        size += symbol ? 33 : 0;
        size += nonAscii ? 100 : 0;
        return size;
    }

    private static bool HasLongRun(string password)
    {
        int run = 1;
        for (int i = 1; i < password.Length; i++)
        {
            run = password[i] == password[i - 1] ? run + 1 : 1;
            if (run >= 3)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasSequence(string password)
    {
        if (password.Length < 4)
        {
            return false;
        }

        int ascending = 1;
        int descending = 1;

        for (int i = 1; i < password.Length; i++)
        {
            int delta = password[i] - password[i - 1];
            ascending = delta == 1 ? ascending + 1 : 1;
            descending = delta == -1 ? descending + 1 : 1;

            if (ascending >= 4 || descending >= 4)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsCommonPattern(string password)
    {
        string normalized = password.ToLowerInvariant();
        return CommonPatterns.Any(pattern => normalized.Contains(pattern, StringComparison.Ordinal));
    }
}
