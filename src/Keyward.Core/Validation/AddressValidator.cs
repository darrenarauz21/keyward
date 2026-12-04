using System.Globalization;
using System.Net;

namespace Keyward.Core.Validation;

/// <summary>
/// Accepts the shapes people actually store in a vault, not just well formed URLs:
/// a bare host (<c>aws.services-44363m.com</c>), a single label (<c>intranet</c>),
/// an IPv4 or bracketed IPv6 literal, any of those with a port and a path, and of
/// course a full URL with a scheme.
///
/// The value is stored exactly as typed. Normalisation only happens when the
/// address is about to be opened in a browser.
/// </summary>
public static class AddressValidator
{
    public const int MaximumLength = 2048;

    private const int MaximumLabelLength = 63;
    private const int MaximumHostLength = 253;

    /// <summary>Schemes that may appear before <c>://</c>. Anything else is rejected.</summary>
    private static readonly string[] AllowedSchemes =
    [
        "http", "https", "ftp", "ftps", "sftp", "ssh", "rdp", "vnc", "smb", "file", "mailto",
    ];

    /// <summary>True when the value can be stored as an address.</summary>
    public static bool IsValid(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            // An entry without an address is perfectly normal.
            return true;
        }

        string trimmed = address.Trim();

        if (trimmed.Length > MaximumLength || trimmed.Any(char.IsWhiteSpace))
        {
            return false;
        }

        return TrySplitScheme(trimmed, out string? scheme, out string remainder)
            ? IsKnownScheme(scheme) && IsValidAuthorityAndPath(remainder)
            : IsValidAuthorityAndPath(trimmed);
    }

    /// <summary>
    /// Returns the value in a form a browser will accept, adding <c>https://</c>
    /// when the user typed a bare host. Returns <c>null</c> when it is not valid.
    /// </summary>
    public static string? NormalizeForBrowsing(string? address)
    {
        if (string.IsNullOrWhiteSpace(address) || !IsValid(address))
        {
            return null;
        }

        string trimmed = address.Trim();

        return TrySplitScheme(trimmed, out _, out _) ? trimmed : $"https://{trimmed}";
    }

    private static bool TrySplitScheme(string value, out string? scheme, out string remainder)
    {
        int separator = value.IndexOf("://", StringComparison.Ordinal);

        if (separator > 0)
        {
            scheme = value[..separator];
            remainder = value[(separator + 3)..];
            return true;
        }

        // mailto: and similar carry no authority; treat the whole tail as the path.
        int colon = value.IndexOf(':');

        if (colon > 0 && !IsAllDigits(value[(colon + 1)..].Split('/')[0]))
        {
            scheme = value[..colon];

            if (IsKnownScheme(scheme))
            {
                remainder = value[(colon + 1)..];
                return true;
            }
        }

        scheme = null;
        remainder = value;
        return false;
    }

    private static bool IsKnownScheme(string? scheme) =>
        scheme is not null
        && AllowedSchemes.Contains(scheme, StringComparer.OrdinalIgnoreCase);

    /// <summary>Splits off the path, query and fragment, then validates the host and port.</summary>
    private static bool IsValidAuthorityAndPath(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        // Credentials in the authority are allowed but ignored for validation.
        int at = value.IndexOf('@');
        int firstSlash = value.IndexOfAny(['/', '?', '#']);

        if (at > 0 && (firstSlash < 0 || at < firstSlash))
        {
            value = value[(at + 1)..];
            firstSlash = value.IndexOfAny(['/', '?', '#']);
        }

        string authority = firstSlash < 0 ? value : value[..firstSlash];

        return authority.Length > 0 && IsValidAuthority(authority);
    }

    private static bool IsValidAuthority(string authority)
    {
        string host = authority;

        if (host.StartsWith('['))
        {
            // Bracketed IPv6, optionally followed by :port.
            int close = host.IndexOf(']');

            if (close < 0 || !IPAddress.TryParse(host[1..close], out _))
            {
                return false;
            }

            return close == host.Length - 1 || IsValidPort(host[(close + 1)..]);
        }

        int lastColon = host.LastIndexOf(':');

        if (lastColon >= 0)
        {
            if (!IsValidPort(host[lastColon..]))
            {
                return false;
            }

            host = host[..lastColon];
        }

        return IPAddress.TryParse(host, out _) || IsValidHostName(host);
    }

    private static bool IsValidPort(string portWithColon)
    {
        if (portWithColon.Length < 2 || portWithColon[0] != ':')
        {
            return false;
        }

        return ushort.TryParse(
            portWithColon[1..],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out ushort port) && port > 0;
    }

    /// <summary>
    /// DNS name rules, deliberately permissive: a single label is accepted because
    /// intranet hosts have no dot, and an all-digit label is accepted because
    /// hostnames like <c>44363m</c> and <c>services-44363m</c> are real.
    /// </summary>
    private static bool IsValidHostName(string host)
    {
        if (host.Length is 0 or > MaximumHostLength)
        {
            return false;
        }

        // A single trailing dot is the valid absolute form.
        if (host.EndsWith('.'))
        {
            host = host[..^1];
        }

        foreach (string label in host.Split('.'))
        {
            if (!IsValidLabel(label))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidLabel(string label)
    {
        if (label.Length is 0 or > MaximumLabelLength
            || label.StartsWith('-') || label.EndsWith('-'))
        {
            return false;
        }

        foreach (char character in label)
        {
            // Letters covers internationalised domain names typed directly.
            if (!char.IsLetterOrDigit(character) && character != '-' && character != '_')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAllDigits(string value) =>
        value.Length > 0 && value.All(char.IsAsciiDigit);
}
