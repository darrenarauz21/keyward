using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Tests;

/// <summary>Fixed clock so time dependent behaviour is deterministic.</summary>
internal sealed class FixedClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

/// <summary>In-memory entries, so the audit can be tested without a vault.</summary>
internal sealed class FakeCredentialService : ICredentialService
{
    private readonly List<CredentialEntry> entries = [];
    private readonly List<DeletedCredential> trashed = [];

    internal void Add(CredentialEntry entry) => entries.Add(entry);

    public Task<IReadOnlyList<CredentialEntry>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CredentialEntry>>(entries);

    public Task<CredentialEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(entries.FirstOrDefault(e => e.Id == id));

    public Task<CredentialEntry> CreateAsync(
        CredentialSecret secret,
        Guid? folderId,
        CancellationToken cancellationToken = default)
    {
        var entry = new CredentialEntry { Id = Guid.NewGuid(), FolderId = folderId, Secret = secret };
        entries.Add(entry);
        return Task.FromResult(entry);
    }

    public Task UpdateAsync(CredentialEntry entry, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    /// <summary>
    /// Mirrors the real service: deleting moves the entry to the trash, so it leaves
    /// <see cref="GetAllAsync"/> without being erased.
    /// </summary>
    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        CredentialEntry? entry = entries.FirstOrDefault(e => e.Id == id);

        if (entry is not null)
        {
            entries.Remove(entry);
            trashed.Add(new DeletedCredential
            {
                Entry = entry,
                DeletedAt = DateTimeOffset.UnixEpoch,
                DaysRemaining = TrashPolicy.RetentionDays,
            });
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DeletedCredential>> GetDeletedAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DeletedCredential>>(trashed);

    public Task RestoreAsync(Guid id, CancellationToken cancellationToken = default)
    {
        DeletedCredential? deleted = trashed.FirstOrDefault(d => d.Entry.Id == id);

        if (deleted is not null)
        {
            trashed.Remove(deleted);
            entries.Add(deleted.Entry);
        }

        return Task.CompletedTask;
    }

    public Task DeletePermanentlyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        trashed.RemoveAll(d => d.Entry.Id == id);
        return Task.CompletedTask;
    }

    public Task<int> EmptyTrashAsync(CancellationToken cancellationToken = default)
    {
        int count = trashed.Count;
        trashed.Clear();
        return Task.FromResult(count);
    }

    /// <summary>Nothing ages in a fake, so there is never anything to purge.</summary>
    public Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task<CredentialEntry> RotateSecretAsync(
        Guid id,
        string newSecret,
        string reason,
        CancellationToken cancellationToken = default)
    {
        CredentialEntry entry = entries.First(e => e.Id == id);

        entry.Secret.RotationHistory.Insert(0, new ApiKeyRotation
        {
            PreviousValue = entry.Secret.Password,
            RetiredAt = DateTimeOffset.UnixEpoch,
            Reason = reason,
        });

        entry.Secret.Password = newSecret;
        return Task.FromResult(entry);
    }
}

/// <summary>Settings held in memory, starting from the defaults.</summary>
internal sealed class FakeAppSettingsService : IAppSettingsService
{
    internal AppSettings Settings { get; set; } = new();

    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Settings);

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        Settings = settings;
        return Task.CompletedTask;
    }
}

/// <summary>Session that hands out a caller supplied key without any Windows dependency.</summary>
internal sealed class FakeVaultSession(byte[] key) : IVaultSession
{
    private byte[]? key = key;

    public bool IsUnlocked => key is not null;

    public event EventHandler? StateChanged;

    public T UseKey<T>(Func<ReadOnlyMemory<byte>, T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return action(key ?? throw new InvalidOperationException("Locked."));
    }

    public void Lock()
    {
        key = null;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>In-memory recovery code store.</summary>
internal sealed class FakeRecoveryCodeRepository : IRecoveryCodeRepository
{
    private readonly List<(long Id, RecoveryCodeSeed Seed, DateTimeOffset? UsedAt)> rows = [];

    public Task<IReadOnlyList<RecoveryCodeRecord>> GetUnusedAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<RecoveryCodeRecord> unused =
        [
            .. rows
                .Where(row => row.UsedAt is null)
                .Select(row => new RecoveryCodeRecord(row.Id, row.Seed.Salt, row.Seed.SealedKey)),
        ];

        return Task.FromResult(unused);
    }

    public Task ReplaceAllAsync(
        IReadOnlyList<RecoveryCodeSeed> seeds,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken = default)
    {
        rows.Clear();

        for (int i = 0; i < seeds.Count; i++)
        {
            rows.Add((i + 1, seeds[i], null));
        }

        return Task.CompletedTask;
    }

    public Task MarkUsedAsync(long id, DateTimeOffset usedAt, CancellationToken cancellationToken = default)
    {
        int index = rows.FindIndex(row => row.Id == id);

        if (index >= 0)
        {
            rows[index] = (rows[index].Id, rows[index].Seed, usedAt);
        }

        return Task.CompletedTask;
    }

    public Task<int> CountUnusedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(rows.Count(row => row.UsedAt is null));
}
