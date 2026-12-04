namespace Keyward.Core.Abstractions;

/// <summary>
/// Validates a password against the current Windows account.
/// Implementations must never persist or transmit the supplied password.
/// </summary>
public interface IWindowsCredentialValidator
{
    /// <summary>Domain or machine name that owns the current account.</summary>
    string CurrentDomain { get; }

    string CurrentUserName { get; }

    /// <summary>Security identifier of the interactive user, used to bind a vault to its owner.</summary>
    string CurrentUserSid { get; }

    /// <summary>Checks the password without creating an interactive logon session.</summary>
    CredentialValidationResult Validate(ReadOnlySpan<char> password);

    /// <summary>
    /// True when the account signs in without a password, in which case the account
    /// password cannot protect anything and another method must be offered.
    /// </summary>
    bool HasBlankPassword();
}

public enum CredentialValidationResult
{
    Valid,
    InvalidPassword,
    AccountUnavailable,
    Unsupported,
}
