using Keyward.Core.Models;

namespace Keyward.Core.Abstractions;

/// <summary>Outcome of verifying a credential before any key material is derived.</summary>
public enum AuthenticationStatus
{
    Success,

    /// <summary>The password or PIN did not match.</summary>
    InvalidSecret,

    /// <summary>The method cannot be used on this machine or account.</summary>
    Unavailable,

    /// <summary>The user dismissed the system prompt.</summary>
    Cancelled,
}

/// <summary>
/// Result of an authentication attempt. <see cref="KeyPhrase"/> is the material fed
/// into the key derivation function; it is never persisted and never leaves the process.
/// </summary>
public sealed record AuthenticationOutcome(AuthenticationStatus Status, ReadOnlyMemory<char> KeyPhrase)
{
    public static AuthenticationOutcome Failure(AuthenticationStatus status) =>
        new(status, ReadOnlyMemory<char>.Empty);

    public bool IsSuccess => Status == AuthenticationStatus.Success;
}

/// <summary>
/// One way of proving the user's identity. Each implementation is responsible for
/// verification only; wrapping and unwrapping the vault key stays in the vault service.
/// </summary>
public interface IAuthenticationStrategy
{
    VaultAuthMode Mode { get; }

    /// <summary>Whether this method can be used right now on this machine.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies the user and returns the key phrase to derive from.
    /// <paramref name="salt"/> lets a hardware backed method bind its material to this vault.
    /// </summary>
    Task<AuthenticationOutcome> AuthenticateAsync(
        ReadOnlyMemory<char> secret,
        ReadOnlyMemory<byte> salt,
        bool isEnrollment,
        CancellationToken cancellationToken = default);
}

/// <summary>Reports which authentication methods this machine supports.</summary>
public interface IAuthMethodProbe
{
    Task<AuthMethodAvailability> DetectAsync(CancellationToken cancellationToken = default);
}
