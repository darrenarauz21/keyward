using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Security;

/// <summary>
/// Fallback for accounts without usable Windows credentials. The PIN itself is the
/// key phrase, so it is never stored: an incorrect PIN simply fails to unwrap the key.
/// </summary>
public sealed class ApplicationPinAuthenticationStrategy : IAuthenticationStrategy
{
    public VaultAuthMode Mode => VaultAuthMode.ApplicationPin;

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    public Task<AuthenticationOutcome> AuthenticateAsync(
        ReadOnlyMemory<char> secret,
        ReadOnlyMemory<byte> salt,
        bool isEnrollment,
        CancellationToken cancellationToken = default)
    {
        // Enrolment is the only moment the policy can still be enforced; afterwards a
        // wrong PIN is rejected by the key unwrap itself.
        if (isEnrollment && !PinPolicy.IsAcceptable(secret.Span))
        {
            return Task.FromResult(AuthenticationOutcome.Failure(AuthenticationStatus.InvalidSecret));
        }

        if (secret.IsEmpty)
        {
            return Task.FromResult(AuthenticationOutcome.Failure(AuthenticationStatus.InvalidSecret));
        }

        return Task.FromResult(new AuthenticationOutcome(AuthenticationStatus.Success, secret));
    }
}
