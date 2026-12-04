using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>Applies encryption around the credential repository.</summary>
public sealed class CredentialService : ICredentialService
{
    private const string Scope = "credential";

    private readonly ICredentialRepository repository;
    private readonly PayloadSerializer serializer;
    private readonly IClock clock;

    public CredentialService(
        ICredentialRepository repository,
        IPayloadProtector protector,
        IVaultSession session,
        IClock clock)
    {
        this.repository = repository;
        this.clock = clock;
        serializer = new PayloadSerializer(protector, session);
    }

    public async Task<IReadOnlyList<CredentialEntry>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CredentialRecord> records = await repository.GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        var entries = new List<CredentialEntry>(records.Count);
        foreach (CredentialRecord record in records)
        {
            entries.Add(Map(record));
        }

        return entries;
    }

    public async Task<CredentialEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        CredentialRecord? record = await repository.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return record is null ? null : Map(record);
    }

    public async Task<CredentialEntry> CreateAsync(
        CredentialSecret secret,
        Guid? folderId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(secret);

        DateTimeOffset now = clock.UtcNow;
        var entry = new CredentialEntry
        {
            Id = Guid.NewGuid(),
            FolderId = folderId,
            IsFavorite = false,
            CreatedAt = now,
            UpdatedAt = now,
            PasswordUpdatedAt = now,
            Secret = secret,
        };

        await repository.InsertAsync(ToRecord(entry), cancellationToken).ConfigureAwait(false);
        return entry;
    }

    public async Task UpdateAsync(CredentialEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        CredentialRecord? existing = await repository.GetAsync(entry.Id, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            throw new InvalidOperationException($"Entry {entry.Id} no longer exists.");
        }

        CredentialEntry previous = Map(existing);
        entry.UpdatedAt = clock.UtcNow;

        if (!string.Equals(previous.Secret.Password, entry.Secret.Password, StringComparison.Ordinal))
        {
            entry.PasswordUpdatedAt = entry.UpdatedAt;
        }

        await repository.UpdateAsync(ToRecord(entry), cancellationToken).ConfigureAwait(false);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.SoftDeleteAsync(id, clock.UtcNow, cancellationToken);

    public async Task<IReadOnlyList<DeletedCredential>> GetDeletedAsync(
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CredentialRecord> records = await repository.GetDeletedAsync(cancellationToken)
            .ConfigureAwait(false);

        DateTimeOffset now = clock.UtcNow;
        var deleted = new List<DeletedCredential>(records.Count);

        foreach (CredentialRecord record in records)
        {
            // GetDeletedAsync only returns rows with a timestamp, but the column is
            // nullable, so the type still has to be narrowed here.
            if (record.DeletedAt is not { } deletedAt)
            {
                continue;
            }

            deleted.Add(new DeletedCredential
            {
                Entry = Map(record),
                DeletedAt = deletedAt,
                DaysRemaining = TrashPolicy.DaysRemaining(deletedAt, now),
            });
        }

        return deleted;
    }

    public Task RestoreAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.RestoreAsync(id, cancellationToken);

    public Task DeletePermanentlyAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.DeleteAsync(id, cancellationToken);

    public async Task<int> EmptyTrashAsync(CancellationToken cancellationToken = default)
    {
        // A cutoff in the future catches everything currently in the trash, which keeps
        // emptying it and purging it on one code path instead of two.
        return await repository
            .PurgeDeletedBeforeAsync(clock.UtcNow.AddDays(1), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
    {
        return await repository
            .PurgeDeletedBeforeAsync(TrashPolicy.CutoffFrom(clock.UtcNow), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<CredentialEntry> RotateSecretAsync(
        Guid id,
        string newSecret,
        string reason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(newSecret);

        CredentialRecord? record = await repository.GetAsync(id, cancellationToken).ConfigureAwait(false);

        if (record is null)
        {
            throw new InvalidOperationException($"Entry {id} no longer exists.");
        }

        CredentialEntry entry = Map(record);
        DateTimeOffset now = clock.UtcNow;

        // The outgoing value is kept so a service still presenting it can be traced.
        if (!string.IsNullOrEmpty(entry.Secret.Password))
        {
            entry.Secret.RotationHistory.Insert(0, new ApiKeyRotation
            {
                PreviousValue = entry.Secret.Password,
                RetiredAt = now,
                Reason = reason,
            });
        }

        entry.Secret.Password = newSecret;
        entry.Secret.IssuedAt = now;
        entry.UpdatedAt = now;
        entry.PasswordUpdatedAt = now;

        await repository.UpdateAsync(ToRecord(entry), cancellationToken).ConfigureAwait(false);
        return entry;
    }

    private CredentialEntry Map(CredentialRecord record)
    {
        CredentialSecret secret = serializer.Open(
            record.Payload,
            VaultJsonContext.Default.CredentialSecret,
            PayloadSerializer.AssociatedDataFor(Scope, record.Id));

        return new CredentialEntry
        {
            Id = record.Id,
            FolderId = record.FolderId,
            IsFavorite = record.IsFavorite,
            CreatedAt = record.CreatedAt,
            UpdatedAt = record.UpdatedAt,
            PasswordUpdatedAt = record.PasswordUpdatedAt,
            Secret = secret,
        };
    }

    private CredentialRecord ToRecord(CredentialEntry entry)
    {
        byte[] payload = serializer.Seal(
            entry.Secret,
            VaultJsonContext.Default.CredentialSecret,
            PayloadSerializer.AssociatedDataFor(Scope, entry.Id));

        return new CredentialRecord(
            entry.Id,
            entry.FolderId,
            entry.IsFavorite,
            payload,
            entry.CreatedAt,
            entry.UpdatedAt,
            entry.PasswordUpdatedAt);
    }
}
