using Keyward.Core.Models;

namespace Keyward.Core.Abstractions;

/// <summary>Vault lifecycle: creation, unlocking, locking, recovery and key rotation.</summary>
public interface IVaultService
{
    bool VaultExists { get; }

    /// <summary>Authentication methods this machine and account support.</summary>
    Task<AuthMethodAvailability> DetectMethodsAsync(CancellationToken cancellationToken = default);

    /// <summary>Method chosen when the vault was created, or <c>null</c> when no vault exists yet.</summary>
    Task<VaultAuthMode?> GetConfiguredModeAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates the database, seals a fresh random key and issues recovery codes.</summary>
    Task<VaultInitializationResult> InitializeAsync(
        VaultCredential credential,
        CancellationToken cancellationToken = default);

    Task<UnlockResult> UnlockAsync(VaultCredential credential, CancellationToken cancellationToken = default);

    /// <summary>
    /// Re-seals the key after the Windows password or PIN changed.
    /// Requires the secret that was in use when the vault was last sealed.
    /// </summary>
    Task<UnlockResult> RotateProtectionAsync(
        VaultCredential previous,
        VaultCredential current,
        CancellationToken cancellationToken = default);

    /// <summary>Opens the vault with a one-time recovery code and re-seals it under a new credential.</summary>
    Task<UnlockResult> RecoverAsync(
        ReadOnlyMemory<char> recoveryCode,
        VaultCredential newCredential,
        CancellationToken cancellationToken = default);

    /// <summary>Discards the remaining codes and issues a fresh set. Requires an unlocked vault.</summary>
    Task<RecoveryCodeSet> RegenerateRecoveryCodesAsync(CancellationToken cancellationToken = default);

    Task<int> CountRemainingRecoveryCodesAsync(CancellationToken cancellationToken = default);

    void Lock();
}
