namespace Keyward.Core.Models;

/// <summary>Configuration for <see cref="Abstractions.IPasswordGenerator"/>.</summary>
public sealed class PasswordGeneratorOptions
{
    public const int MinimumLength = 4;
    public const int MaximumLength = 128;

    public int Length { get; set; } = 20;

    public bool IncludeLowercase { get; set; } = true;

    public bool IncludeUppercase { get; set; } = true;

    public bool IncludeDigits { get; set; } = true;

    public bool IncludeSymbols { get; set; } = true;

    public bool ExcludeAmbiguous { get; set; } = true;

    /// <summary>When true the result contains at least one character of every enabled set.</summary>
    public bool RequireEveryEnabledSet { get; set; } = true;

    public PasswordGeneratorOptions Clone() => new()
    {
        Length = Length,
        IncludeLowercase = IncludeLowercase,
        IncludeUppercase = IncludeUppercase,
        IncludeDigits = IncludeDigits,
        IncludeSymbols = IncludeSymbols,
        ExcludeAmbiguous = ExcludeAmbiguous,
        RequireEveryEnabledSet = RequireEveryEnabledSet,
    };
}
