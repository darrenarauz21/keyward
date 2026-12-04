namespace Keyward.Core.Models;

public enum PasswordStrengthLevel
{
    Empty = 0,
    VeryWeak = 1,
    Weak = 2,
    Fair = 3,
    Strong = 4,
    VeryStrong = 5,
}

/// <summary>Result of a strength evaluation. Scores are heuristic, not a guarantee.</summary>
public sealed record PasswordStrengthResult(
    PasswordStrengthLevel Level,
    double EntropyBits,
    IReadOnlyList<PasswordWeakness> Weaknesses)
{
    public static PasswordStrengthResult Empty { get; } =
        new(PasswordStrengthLevel.Empty, 0, Array.Empty<PasswordWeakness>());
}

public enum PasswordWeakness
{
    TooShort,
    SingleCharacterSet,
    RepeatedCharacters,
    SequentialCharacters,
    CommonPattern,
}
