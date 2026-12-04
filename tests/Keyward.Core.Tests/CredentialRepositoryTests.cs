using Keyward.Core.Abstractions;
using Keyward.Core.Configuration;
using Keyward.Core.Data;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>Round-trips records through a real SQLite file in a temporary directory.</summary>
public sealed class CredentialRepositoryTests : IAsyncLifetime, IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"keyward-tests-{Guid.NewGuid():N}");
    private SqliteConnectionFactory factory = null!;
    private CredentialRepository repository = null!;

    public async Task InitializeAsync()
    {
        factory = new SqliteConnectionFactory(new VaultPaths(root));
        await new DatabaseInitializer(factory).EnsureCreatedAsync();
        repository = new CredentialRepository(factory);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InsertAsync_ThenGetAsync_ReturnsTheSameRecord()
    {
        CredentialRecord record = CreateRecord();

        await repository.InsertAsync(record);
        CredentialRecord? loaded = await repository.GetAsync(record.Id);

        Assert.NotNull(loaded);
        Assert.Equal(record.Id, loaded.Id);
        Assert.Equal(record.Payload, loaded.Payload);
        Assert.Equal(record.IsFavorite, loaded.IsFavorite);
        Assert.Equal(record.CreatedAt.ToUnixTimeSeconds(), loaded.CreatedAt.ToUnixTimeSeconds());
    }

    [Fact]
    public async Task UpdateAsync_ReplacesThePayload()
    {
        CredentialRecord record = CreateRecord();
        await repository.InsertAsync(record);

        byte[] newPayload = [9, 9, 9];
        await repository.UpdateAsync(record with { Payload = newPayload, IsFavorite = true });

        CredentialRecord? loaded = await repository.GetAsync(record.Id);

        Assert.NotNull(loaded);
        Assert.Equal(newPayload, loaded.Payload);
        Assert.True(loaded.IsFavorite);
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheRecord()
    {
        CredentialRecord record = CreateRecord();
        await repository.InsertAsync(record);

        await repository.DeleteAsync(record.Id);

        Assert.Null(await repository.GetAsync(record.Id));
        Assert.Equal(0, await repository.CountAsync());
    }

    [Fact]
    public async Task GetAllAsync_ReturnsEveryRecord()
    {
        await repository.InsertAsync(CreateRecord());
        await repository.InsertAsync(CreateRecord());

        Assert.Equal(2, (await repository.GetAllAsync()).Count);
        Assert.Equal(2, await repository.CountAsync());
    }

    [Fact]
    public async Task EnsureCreatedAsync_IsIdempotent()
    {
        await new DatabaseInitializer(factory).EnsureCreatedAsync();
        await new DatabaseInitializer(factory).EnsureCreatedAsync();

        Assert.Equal(0, await repository.CountAsync());
    }

    // ------------------------------------------------------------------------ trash

    [Fact]
    public async Task SoftDeleteAsync_HidesTheEntryWithoutErasingIt()
    {
        CredentialRecord record = CreateRecord();
        await repository.InsertAsync(record);

        await repository.SoftDeleteAsync(record.Id, DateTimeOffset.UtcNow);

        Assert.Empty(await repository.GetAllAsync());
        Assert.Equal(0, await repository.CountAsync());

        // The payload has to still be there, or restoring would hand back nothing.
        CredentialRecord? stored = await repository.GetAsync(record.Id);
        Assert.NotNull(stored);
        Assert.NotNull(stored!.DeletedAt);
        Assert.Equal(record.Payload, stored.Payload);
    }

    [Fact]
    public async Task GetDeletedAsync_ReturnsOnlyTrashedEntries()
    {
        CredentialRecord live = CreateRecord();
        CredentialRecord deleted = CreateRecord();

        await repository.InsertAsync(live);
        await repository.InsertAsync(deleted);
        await repository.SoftDeleteAsync(deleted.Id, DateTimeOffset.UtcNow);

        IReadOnlyList<CredentialRecord> trashed = await repository.GetDeletedAsync();

        Assert.Equal(deleted.Id, Assert.Single(trashed).Id);
    }

    [Fact]
    public async Task RestoreAsync_BringsTheEntryBackToTheLiveList()
    {
        CredentialRecord record = CreateRecord();
        await repository.InsertAsync(record);
        await repository.SoftDeleteAsync(record.Id, DateTimeOffset.UtcNow);

        await repository.RestoreAsync(record.Id);

        Assert.Equal(record.Id, Assert.Single(await repository.GetAllAsync()).Id);
        Assert.Empty(await repository.GetDeletedAsync());
    }

    [Fact]
    public async Task SoftDeleteAsync_DoesNotExtendTheWindowWhenRepeated()
    {
        CredentialRecord record = CreateRecord();
        await repository.InsertAsync(record);

        DateTimeOffset first = DateTimeOffset.UtcNow.AddDays(-20);
        await repository.SoftDeleteAsync(record.Id, first);
        await repository.SoftDeleteAsync(record.Id, DateTimeOffset.UtcNow);

        CredentialRecord? stored = await repository.GetAsync(record.Id);
        Assert.Equal(first, stored!.DeletedAt!.Value);
    }

    [Fact]
    public async Task UpdateAsync_LeavesAnEntryInTheTrash()
    {
        CredentialRecord record = CreateRecord();
        await repository.InsertAsync(record);
        await repository.SoftDeleteAsync(record.Id, DateTimeOffset.UtcNow);

        // An ordinary save must not quietly resurrect something the user deleted.
        await repository.UpdateAsync(record with { Payload = [9, 9] });

        Assert.Empty(await repository.GetAllAsync());
        Assert.Single(await repository.GetDeletedAsync());
    }

    [Fact]
    public async Task PurgeDeletedBeforeAsync_ErasesOnlyWhatIsPastTheCutoff()
    {
        CredentialRecord live = CreateRecord();
        CredentialRecord recent = CreateRecord();
        CredentialRecord old = CreateRecord();

        await repository.InsertAsync(live);
        await repository.InsertAsync(recent);
        await repository.InsertAsync(old);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        await repository.SoftDeleteAsync(recent.Id, now.AddDays(-1));
        await repository.SoftDeleteAsync(old.Id, now.AddDays(-40));

        int purged = await repository.PurgeDeletedBeforeAsync(now.AddDays(-30));

        Assert.Equal(1, purged);
        Assert.Null(await repository.GetAsync(old.Id));
        Assert.NotNull(await repository.GetAsync(recent.Id));
        Assert.NotNull(await repository.GetAsync(live.Id));
    }

    private static CredentialRecord CreateRecord()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return new CredentialRecord(Guid.NewGuid(), null, false, [1, 2, 3, 4], now, now, now);
    }
}
