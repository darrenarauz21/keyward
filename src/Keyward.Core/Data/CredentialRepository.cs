using Keyward.Core.Abstractions;
using Microsoft.Data.Sqlite;

namespace Keyward.Core.Data;

/// <summary>Persists entries. The repository never sees plaintext: it stores opaque payloads.</summary>
public sealed class CredentialRepository(ISqliteConnectionFactory connectionFactory) : ICredentialRepository
{
    private const string SelectColumns =
        "id, folder_id, is_favorite, payload, created_at, updated_at, password_updated_at, deleted_at";

    private readonly ISqliteConnectionFactory connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public Task<IReadOnlyList<CredentialRecord>> GetAllAsync(CancellationToken cancellationToken = default) =>
        QueryAsync(
            $"SELECT {SelectColumns} FROM credentials WHERE deleted_at IS NULL ORDER BY updated_at DESC;",
            cancellationToken);

    public Task<IReadOnlyList<CredentialRecord>> GetDeletedAsync(CancellationToken cancellationToken = default) =>
        QueryAsync(
            $"SELECT {SelectColumns} FROM credentials WHERE deleted_at IS NOT NULL ORDER BY deleted_at DESC;",
            cancellationToken);

    public async Task<CredentialRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();

        // Deliberately not filtered on deleted_at: restoring an entry has to find it.
        command.CommandText = $"SELECT {SelectColumns} FROM credentials WHERE id = $id;";
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(id));

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Map(reader) : null;
    }

    public async Task InsertAsync(CredentialRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO credentials
                (id, folder_id, is_favorite, payload, created_at, updated_at, password_updated_at, deleted_at)
            VALUES
                ($id, $folder, $favorite, $payload, $created, $updated, $passwordUpdated, $deleted);
            """;

        BindWritableParameters(command, record);
        command.Parameters.AddWithValue("$created", SqliteValueReader.ToStorage(record.CreatedAt));
        command.Parameters.AddWithValue(
            "$deleted",
            record.DeletedAt is { } deletedAt ? SqliteValueReader.ToStorage(deletedAt) : DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(CredentialRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE credentials
            SET folder_id = $folder,
                is_favorite = $favorite,
                payload = $payload,
                updated_at = $updated,
                password_updated_at = $passwordUpdated
            WHERE id = $id;
            """;

        // deleted_at is deliberately absent: trash state moves only through
        // SoftDeleteAsync and RestoreAsync, so an ordinary save can never
        // resurrect an entry the user has thrown away.

        BindWritableParameters(command, record);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SoftDeleteAsync(
        Guid id,
        DateTimeOffset deletedAt,
        CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();

        // An entry already in the trash keeps its original timestamp, so deleting it
        // twice cannot quietly extend the retention window.
        command.CommandText =
            "UPDATE credentials SET deleted_at = $deleted WHERE id = $id AND deleted_at IS NULL;";
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(id));
        command.Parameters.AddWithValue("$deleted", SqliteValueReader.ToStorage(deletedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RestoreAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE credentials SET deleted_at = NULL WHERE id = $id;";
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(id));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM credentials WHERE id = $id;";
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(id));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> PurgeDeletedBeforeAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "DELETE FROM credentials WHERE deleted_at IS NOT NULL AND deleted_at < $cutoff;";
        command.Parameters.AddWithValue("$cutoff", SqliteValueReader.ToStorage(cutoff));

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(1) FROM credentials WHERE deleted_at IS NULL;";
        object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<IReadOnlyList<CredentialRecord>> QueryAsync(
        string sql,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;

        var records = new List<CredentialRecord>();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            records.Add(Map(reader));
        }

        return records;
    }

    private static void BindWritableParameters(SqliteCommand command, CredentialRecord record)
    {
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(record.Id));
        command.Parameters.AddWithValue(
            "$folder",
            record.FolderId is { } folderId ? SqliteValueReader.ToStorage(folderId) : DBNull.Value);
        command.Parameters.AddWithValue("$favorite", record.IsFavorite ? 1 : 0);
        command.Parameters.AddWithValue("$payload", record.Payload);
        command.Parameters.AddWithValue("$updated", SqliteValueReader.ToStorage(record.UpdatedAt));
        command.Parameters.AddWithValue(
            "$passwordUpdated",
            SqliteValueReader.ToStorage(record.PasswordUpdatedAt));
    }

    private static CredentialRecord Map(SqliteDataReader reader) => new(
        SqliteValueReader.ReadGuid(reader, 0),
        SqliteValueReader.ReadNullableGuid(reader, 1),
        reader.GetInt32(2) != 0,
        SqliteValueReader.ReadBlob(reader, 3),
        SqliteValueReader.ReadTimestamp(reader, 4),
        SqliteValueReader.ReadTimestamp(reader, 5),
        SqliteValueReader.ReadTimestamp(reader, 6),
        SqliteValueReader.ReadNullableTimestamp(reader, 7));
}
