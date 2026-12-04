using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Security;

/// <summary>
/// Verifies the password of the interactive Windows account and uses it as the
/// key phrase, so the vault key is bound to something only the user knows.
/// </summary>
public sealed class WindowsPasswordAuthenticationStrategy(IWindowsCredentialValidator validator)
    : IAuthenticationStrategy
{
    private readonly IWindowsCredentialValidator validator = validator;

    public VaultAuthMode Mode => VaultAuthMode.WindowsPassword;

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(!validator.HasBlankPassword());

    public Task<AuthenticationOutcome> AuthenticateAsync(
        ReadOnlyMemory<char> secret,
        ReadOnlyMemory<byte> salt,
        bool isEnrollment,
        CancellationToken cancellationToken = default)
    {
        AuthenticationOutcome outcome = validator.Validate(secret.Span) switch
        {
            CredentialValidationResult.Valid => new AuthenticationOutcome(
                AuthenticationStatus.Success,
                secret),
            CredentialValidationResult.InvalidPassword =>
                AuthenticationOutcome.Failure(AuthenticationStatus.InvalidSecret),
            _ => AuthenticationOutcome.Failure(AuthenticationStatus.Unavailable),
        };

        return Task.FromResult(outcome);
    }
}
