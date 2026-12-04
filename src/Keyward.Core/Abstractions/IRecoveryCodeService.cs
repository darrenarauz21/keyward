using Keyward.Core.Models;

namespace Keyward.Core.Abstractions;

/// <summary>
/// Issues and redeems one-time recovery codes. A code seals its own copy of the
/// vault key with material derived only from the code, so it works even when the
/// Windows profile or the enrolled credential is gone.
/// </summary>
public interface IRecoveryCodeService
{
    /// <summary>Discards any previous codes and issues a fresh set. Requires an unlocked vault.</summary>
    Task<RecoveryCodeSet> RegenerateAsync(CancellationToken cancellationToken = default);

    /// <summary>How many issued codes have not been used yet.</summary>
    Task<int> CountRemainingAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the vault key with a recovery code and marks that code as used.
    /// Returns <c>null</c> when no stored code matches.
    /// </summary>
    Task<byte[]?> RedeemAsync(ReadOnlyMemory<char> code, CancellationToken cancellationToken = default);
}

/// <summary>Persists sealed copies of the vault key, one per issued code.</summary>
public interface IRecoveryCodeRepository
{
    Task<IReadOnlyList<RecoveryCodeRecord>> GetUnusedAsync(CancellationToken cancellationToken = default);

    Task ReplaceAllAsync(
        IReadOnlyList<RecoveryCodeSeed> seeds,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken = default);

    Task MarkUsedAsync(long id, DateTimeOffset usedAt, CancellationToken cancellationToken = default);

    Task<int> CountUnusedAsync(CancellationToken cancellationToken = default);
}

/// <summary>Stored shape of an unused recovery code.</summary>
public sealed record RecoveryCodeRecord(long Id, byte[] Salt, byte[] SealedKey);

/// <summary>Values written when a new set of codes is issued.</summary>
public sealed record RecoveryCodeSeed(byte[] Salt, byte[] SealedKey);
