using Keyward.Core.Models;

namespace Keyward.Core.Abstractions;

/// <summary>Encrypted CRUD over vault entries. Requires an unlocked session.</summary>
public interface ICredentialService
{
    Task<IReadOnlyList<CredentialEntry>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<CredentialEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CredentialEntry> CreateAsync(CredentialSecret secret, Guid? folderId, CancellationToken cancellationToken = default);

    Task UpdateAsync(CredentialEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves an entry to the trash, where it stays recoverable for
    /// <see cref="TrashPolicy.RetentionDays"/> days. Nothing is erased here.
    /// </summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Entries in the trash, most recently deleted first.</summary>
    Task<IReadOnlyList<DeletedCredential>> GetDeletedAsync(CancellationToken cancellationToken = default);

    /// <summary>Brings an entry back out of the trash.</summary>
    Task RestoreAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Erases one trashed entry immediately. This cannot be undone.</summary>
    Task DeletePermanentlyAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Erases every trashed entry immediately, and reports how many. Cannot be undone.</summary>
    Task<int> EmptyTrashAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Erases entries whose retention window has closed, and reports how many.
    /// Called on unlock, so the trash cannot outlive its own promise.
    /// </summary>
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the secret and files the previous value in the rotation history with
    /// its retirement date, so a service still presenting the old key can be traced.
    /// </summary>
    Task<CredentialEntry> RotateSecretAsync(
        Guid id,
        string newSecret,
        string reason,
        CancellationToken cancellationToken = default);
}

/// <summary>Encrypted CRUD over folders.</summary>
public interface IFolderService
{
    Task<IReadOnlyList<Folder>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<Folder> CreateAsync(string name, string glyph, CancellationToken cancellationToken = default);

    Task UpdateAsync(Folder folder, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
