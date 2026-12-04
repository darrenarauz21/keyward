using Keyward.Core.Services;

namespace Keyward.Core.Models;

/// <summary>Hash a TOTP is built on. SHA-1 is the default every authenticator assumes.</summary>
public enum TotpAlgorithm
{
    Sha1 = 0,
    Sha256 = 1,
    Sha512 = 2,
}

/// <summary>
/// A parsed second factor.
///
/// The vault stores whatever the service handed the user: a bare Base32 seed or the
/// whole <c>otpauth://</c> URI behind the QR code. Parsing happens on use, so no new
/// field had to be added to the encrypted payload and nothing has to be migrated.
/// </summary>
public sealed class TotpConfiguration
{
    public const int DefaultDigits = 6;
    public const int DefaultPeriodSeconds = 30;

    /// <summary>Longest input accepted. Anything beyond this is not a seed.</summary>
    public const int MaximumInputLength = 1024;

    private const int MinimumDigits = 6;
    private const int MaximumDigits = 8;
    private const int MaximumPeriodSeconds = 300;

    /// <summary>Shared secret, already decoded from Base32.</summary>
    public byte[] Secret { get; init; } = [];

    public TotpAlgorithm Algorithm { get; init; } = TotpAlgorithm.Sha1;

    public int Digits { get; init; } = DefaultDigits;

    public int PeriodSeconds { get; init; } = DefaultPeriodSeconds;

    /// <summary>Service the code belongs to, when the URI carried it.</summary>
    public string Issuer { get; init; } = string.Empty;

    /// <summary>Account the code belongs to, when the URI carried it.</summary>
    public string Account { get; init; } = string.Empty;

    /// <summary>
    /// Reads a bare Base32 seed or a full <c>otpauth://totp/</c> URI. Returns false for
    /// anything it cannot turn into a usable configuration, so the caller never has to
    /// guess whether what the user pasted was valid.
    /// </summary>
    public static bool TryParse(string? value, out TotpConfiguration? configuration)
    {
        configuration = null;

        if (string.IsNullOrWhiteSpace(value) || value.Length > MaximumInputLength)
        {
            return false;
        }

        string trimmed = value.Trim();

        return trimmed.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase)
            ? TryParseUri(trimmed, out configuration)
            : TryParseSeed(trimmed, out configuration);
    }

    private static bool TryParseSeed(string seed, out TotpConfiguration? configuration)
    {
        configuration = null;

        if (!Base32.TryDecode(seed, out byte[] secret))
        {
            return false;
        }

        configuration = new TotpConfiguration { Secret = secret };
        return true;
    }

    private static bool TryParseUri(string value, out TotpConfiguration? configuration)
    {
        configuration = null;

        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
            || !string.Equals(uri.Host, "totp", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Dictionary<string, string> parameters = ParseQuery(uri.Query);

        if (!parameters.TryGetValue("secret", out string? seed)
            || !Base32.TryDecode(seed, out byte[] secret))
        {
            return false;
        }

        if (!TryReadAlgorithm(parameters, out TotpAlgorithm algorithm)
            || !TryReadNumber(parameters, "digits", DefaultDigits, MinimumDigits, MaximumDigits, out int digits)
            || !TryReadNumber(parameters, "period", DefaultPeriodSeconds, 1, MaximumPeriodSeconds, out int period))
        {
            return false;
        }

        (string issuer, string account) = ReadLabel(uri, parameters);

        configuration = new TotpConfiguration
        {
            Secret = secret,
            Algorithm = algorithm,
            Digits = digits,
            PeriodSeconds = period,
            Issuer = issuer,
            Account = account,
        };

        return true;
    }

    /// <summary>The label is <c>issuer:account</c>, and the issuer query wins over it.</summary>
    private static (string Issuer, string Account) ReadLabel(Uri uri, Dictionary<string, string> parameters)
    {
        string label = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        int separator = label.IndexOf(':', StringComparison.Ordinal);

        string issuer = separator >= 0 ? label[..separator] : string.Empty;
        string account = separator >= 0 ? label[(separator + 1)..] : label;

        if (parameters.TryGetValue("issuer", out string? explicitIssuer)
            && !string.IsNullOrWhiteSpace(explicitIssuer))
        {
            issuer = explicitIssuer;
        }

        return (issuer.Trim(), account.Trim());
    }

    private static bool TryReadAlgorithm(Dictionary<string, string> parameters, out TotpAlgorithm algorithm)
    {
        algorithm = TotpAlgorithm.Sha1;

        if (!parameters.TryGetValue("algorithm", out string? value) || string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        switch (value.Trim().ToUpperInvariant())
        {
            case "SHA1":
                algorithm = TotpAlgorithm.Sha1;
                return true;

            case "SHA256":
                algorithm = TotpAlgorithm.Sha256;
                return true;

            case "SHA512":
                algorithm = TotpAlgorithm.Sha512;
                return true;

            default:
                return false;
        }
    }

    private static bool TryReadNumber(
        Dictionary<string, string> parameters,
        string name,
        int fallback,
        int minimum,
        int maximum,
        out int result)
    {
        result = fallback;

        if (!parameters.TryGetValue(name, out string? value) || string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!int.TryParse(value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int parsed))
        {
            return false;
        }

        if (parsed < minimum || parsed > maximum)
        {
            return false;
        }

        result = parsed;
        return true;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = pair.IndexOf('=', StringComparison.Ordinal);

            if (separator <= 0)
            {
                continue;
            }

            string name = Uri.UnescapeDataString(pair[..separator]);
            parameters[name] = Uri.UnescapeDataString(pair[(separator + 1)..]);
        }

        return parameters;
    }
}
