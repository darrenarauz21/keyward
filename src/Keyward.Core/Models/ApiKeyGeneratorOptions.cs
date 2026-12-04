namespace Keyward.Core.Models;

/// <summary>Encoding used for the random part of a generated key.</summary>
public enum ApiKeyFormat
{
    /// <summary>Lower case hexadecimal. Widest compatibility.</summary>
    Hex = 0,

    /// <summary>URL safe base64 without padding. Shortest for the same entropy.</summary>
    Base64Url = 1,

    /// <summary>Crockford style base32: no padding, no look-alike characters.</summary>
    Base32 = 2,
}

/// <summary>
/// Shape of a generated API key. The length is in bytes of entropy, not characters,
/// because that is the number that actually decides how hard the key is to guess.
/// </summary>
public sealed class ApiKeyGeneratorOptions
{
    public const int MinimumEntropyBytes = 16;
    public const int MaximumEntropyBytes = 64;
    public const int MaximumPrefixLength = 32;

    /// <summary>Optional marker such as <c>sk_live_</c>, copied verbatim.</summary>
    public string Prefix { get; set; } = string.Empty;

    public int EntropyBytes { get; set; } = 32;

    public ApiKeyFormat Format { get; set; } = ApiKeyFormat.Base64Url;

    public ApiKeyGeneratorOptions Clone() => new()
    {
        Prefix = Prefix,
        EntropyBytes = EntropyBytes,
        Format = Format,
    };
}
