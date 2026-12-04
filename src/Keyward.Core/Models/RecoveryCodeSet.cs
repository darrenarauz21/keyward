namespace Keyward.Core.Models;

/// <summary>
/// One-time codes that open the vault when the usual method is unavailable.
/// The plaintext codes exist only in this object, only once, right after generation.
/// </summary>
public sealed record RecoveryCodeSet(IReadOnlyList<string> Codes, DateTimeOffset GeneratedAt)
{
    /// <summary>Number of codes issued per generation.</summary>
    public const int CodeCount = 6;

    public static RecoveryCodeSet Empty { get; } = new(Array.Empty<string>(), DateTimeOffset.MinValue);

    public bool HasCodes => Codes.Count > 0;
}
