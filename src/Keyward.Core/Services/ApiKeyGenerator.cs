using System.Text;
using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Generates machine credentials from the platform CSPRNG.
///
/// Unlike a human password there is no reason to shape the output for typing, so
/// the whole budget goes to entropy and the encoding is chosen for whatever the
/// consuming service accepts.
/// </summary>
public sealed class ApiKeyGenerator : IApiKeyGenerator
{
    /// <summary>Crockford alphabet: no I, L, O or U, so a key cannot be misread.</summary>
    private const string Base32Alphabet = "ABCDEFGHJKMNPQRSTVWXYZ0123456789";

    public string Generate(ApiKeyGeneratorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        int entropyBytes = Math.Clamp(
            options.EntropyBytes,
            ApiKeyGeneratorOptions.MinimumEntropyBytes,
            ApiKeyGeneratorOptions.MaximumEntropyBytes);

        byte[] material = SecureRandom.GetBytes(entropyBytes);

        try
        {
            string prefix = options.Prefix.Length > ApiKeyGeneratorOptions.MaximumPrefixLength
                ? options.Prefix[..ApiKeyGeneratorOptions.MaximumPrefixLength]
                : options.Prefix;

            return prefix + Encode(material, options.Format);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(material);
        }
    }

    private static string Encode(byte[] material, ApiKeyFormat format) => format switch
    {
        ApiKeyFormat.Hex => Convert.ToHexStringLower(material),
        ApiKeyFormat.Base32 => ToBase32(material),
        _ => Convert.ToBase64String(material)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_'),
    };

    private static string ToBase32(byte[] material)
    {
        var builder = new StringBuilder((material.Length * 8 / 5) + 1);

        int buffer = 0;
        int bitsAvailable = 0;

        foreach (byte value in material)
        {
            buffer = (buffer << 8) | value;
            bitsAvailable += 8;

            while (bitsAvailable >= 5)
            {
                bitsAvailable -= 5;
                builder.Append(Base32Alphabet[(buffer >> bitsAvailable) & 0x1F]);
            }
        }

        if (bitsAvailable > 0)
        {
            builder.Append(Base32Alphabet[(buffer << (5 - bitsAvailable)) & 0x1F]);
        }

        return builder.ToString();
    }
}
