using Keyward.Core.Abstractions;
using Keyward.Core.Models;
using Windows.Security.Credentials;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace Keyward.Core.Security;

/// <summary>
/// Uses Windows Hello for accounts that sign in with a PIN, fingerprint or face.
///
/// The vault does not merely ask Hello for a yes/no answer: it asks the Hello
/// protected key pair to sign the vault salt. The signature is deterministic, so it
/// can be replayed on every unlock, and it cannot be produced without passing the
/// Hello prompt. Deleting or resetting the Hello credential invalidates it, which is
/// exactly why every vault also carries recovery codes.
/// </summary>
public sealed class WindowsHelloAuthenticationStrategy(IInteractivePromptHost promptHost)
    : IAuthenticationStrategy
{
    // Frozen across the Keyward rename: this is the key name under which the vault
    // key is enrolled in the Windows credential store. Changing it orphans the
    // existing Windows Hello enrolment and locks users out of that unlock path.
    private const string CredentialName = "KeyLocker.Vault.v1";

    private readonly IInteractivePromptHost promptHost = promptHost;

    public VaultAuthMode Mode => VaultAuthMode.WindowsHello;

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await KeyCredentialManager.IsSupportedAsync().AsTask(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Unsupported hardware, no enrolled Hello credential or no WinRT identity.
            return false;
        }
    }

    public async Task<AuthenticationOutcome> AuthenticateAsync(
        ReadOnlyMemory<char> secret,
        ReadOnlyMemory<byte> salt,
        bool isEnrollment,
        CancellationToken cancellationToken = default)
    {
        if (salt.IsEmpty)
        {
            return AuthenticationOutcome.Failure(AuthenticationStatus.Unavailable);
        }

        try
        {
            // Windows positions its prompt over the foreground window; raising the
            // app first keeps the PIN dialog from opening behind it.
            promptHost.BringToForeground();

            KeyCredentialRetrievalResult retrieval = isEnrollment
                ? await KeyCredentialManager
                    .RequestCreateAsync(CredentialName, KeyCredentialCreationOption.ReplaceExisting)
                    .AsTask(cancellationToken).ConfigureAwait(false)
                : await KeyCredentialManager.OpenAsync(CredentialName)
                    .AsTask(cancellationToken).ConfigureAwait(false);

            if (retrieval.Status != KeyCredentialStatus.Success || retrieval.Credential is null)
            {
                return AuthenticationOutcome.Failure(MapStatus(retrieval.Status));
            }

            IBuffer challenge = CryptographicBuffer.CreateFromByteArray(salt.ToArray());
            KeyCredentialOperationResult signature = await retrieval.Credential
                .RequestSignAsync(challenge).AsTask(cancellationToken).ConfigureAwait(false);

            if (signature.Status != KeyCredentialStatus.Success || signature.Result is null)
            {
                return AuthenticationOutcome.Failure(MapStatus(signature.Status));
            }

            CryptographicBuffer.CopyToByteArray(signature.Result, out byte[] signatureBytes);

            // The signature is key material, so it travels as chars straight into the KDF.
            return new AuthenticationOutcome(
                AuthenticationStatus.Success,
                Convert.ToBase64String(signatureBytes).AsMemory());
        }
        catch (OperationCanceledException)
        {
            return AuthenticationOutcome.Failure(AuthenticationStatus.Cancelled);
        }
        catch (Exception)
        {
            return AuthenticationOutcome.Failure(AuthenticationStatus.Unavailable);
        }
    }

    private static AuthenticationStatus MapStatus(KeyCredentialStatus status) => status switch
    {
        KeyCredentialStatus.UserCanceled => AuthenticationStatus.Cancelled,
        KeyCredentialStatus.UserPrefersPassword => AuthenticationStatus.Cancelled,
        KeyCredentialStatus.NotFound => AuthenticationStatus.Unavailable,
        KeyCredentialStatus.UnknownError => AuthenticationStatus.Unavailable,
        KeyCredentialStatus.SecurityDeviceLocked => AuthenticationStatus.Unavailable,
        _ => AuthenticationStatus.InvalidSecret,
    };
}
