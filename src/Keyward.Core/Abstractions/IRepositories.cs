using Keyward.Core.Models;

namespace Keyward.Core.Abstractions;

public interface IVaultMetadataRepository
{
    Task<bool> ExistsAsync(CancellationToken cancellationToken = default);

    Task<VaultMetadata?> GetAsync(CancellationToken cancellationToken = default);

    Task InsertAsync(VaultMetadata metadata, CancellationToken cancellationToken = default);

    Task UpdateAsync(VaultMetadata metadata, CancellationToken cancellationToken = default);
}

public interface ICredentialRepository
{
    /// <summary>Live entries only. Anything in the trash is excluded.</summary>
    Task<IReadOnlyList<CredentialRecord>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Trashed entries, most recently deleted first.</summary>
    Task<IReadOnlyList<CredentialRecord>> GetDeletedAsync(CancellationToken cancellationToken = default);

    /// <summary>Finds an entry whether it is live or in the trash.</summary>
    Task<CredentialRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task InsertAsync(CredentialRecord record, CancellationToken cancellationToken = default);

    Task UpdateAsync(CredentialRecord record, CancellationToken cancellationToken = default);

    /// <summary>Moves an entry to the trash, leaving the encrypted payload untouched.</summary>
    Task SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken = default);

    /// <summary>Brings an entry back out of the trash.</summary>
    Task RestoreAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Erases an entry for good. There is no way back from this one.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Erases every trashed entry deleted before <paramref name="cutoff"/>.</summary>
    Task<int> PurgeDeletedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);

    /// <summary>Counts live entries only.</summary>
    Task<int> CountAsync(CancellationToken cancellationToken = default);
}

public interface IFolderRepository
{
    Task<IReadOnlyList<FolderRecord>> GetAllAsync(CancellationToken cancellationToken = default);

    Task InsertAsync(FolderRecord record, CancellationToken cancellationToken = default);

    Task UpdateAsync(FolderRecord record, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface ISettingsRepository
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);
}

/// <summary>
/// Storage shape of an entry: clear metadata plus an opaque encrypted payload.
/// <see cref="DeletedAt"/> set means the entry is in the trash, not gone.
/// </summary>
public sealed record CredentialRecord(
    Guid Id,
    Guid? FolderId,
    bool IsFavorite,
    byte[] Payload,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset PasswordUpdatedAt,
    DateTimeOffset? DeletedAt = null);

/// <summary>Storage shape of a folder: sort order in clear, name inside the payload.</summary>
public sealed record FolderRecord(
    Guid Id,
    byte[] Payload,
    int SortOrder,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Single row holding this vault's sealed identity seed.</summary>
public interface IIdentityRepository
{
    Task<IdentityRecord?> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes the identity, replacing any previous one.</summary>
    Task SaveAsync(IdentityRecord record, CancellationToken cancellationToken = default);
}

public interface IContactRepository
{
    Task<IReadOnlyList<ContactRecord>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<ContactRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task InsertAsync(ContactRecord record, CancellationToken cancellationToken = default);

    Task UpdateAsync(ContactRecord record, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Drops every contact's verification, used when this vault's identity rotates.</summary>
    Task ClearVerificationAsync(CancellationToken cancellationToken = default);
}

public interface IShareEventRepository
{
    Task<IReadOnlyList<ShareEventRecord>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ShareEventRecord>> GetForContactAsync(
        Guid contactId,
        CancellationToken cancellationToken = default);

    Task InsertAsync(ShareEventRecord record, CancellationToken cancellationToken = default);
}

/// <summary>Storage shape of the identity: the seed is sealed, the date is not.</summary>
public sealed record IdentityRecord(byte[] Seed, DateTimeOffset CreatedAt);

/// <summary>Storage shape of a contact: name and keys live inside the sealed payload.</summary>
public sealed record ContactRecord(
    Guid Id,
    byte[] Payload,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Storage shape of one sharing event. Nothing here identifies the secret itself.</summary>
public sealed record ShareEventRecord(
    Guid CredentialId,
    Guid ContactId,
    int Direction,
    DateTimeOffset OccurredAt);
