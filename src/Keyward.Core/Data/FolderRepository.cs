using Keyward.Core.Abstractions;
using Microsoft.Data.Sqlite;

namespace Keyward.Core.Data;

/// <summary>Persists folders with their name held inside the encrypted payload.</summary>
public sealed class FolderRepository(ISqliteConnectionFactory connectionFactory) : IFolderRepository
{
    private readonly ISqliteConnectionFactory connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public async Task<IReadOnlyList<FolderRecord>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT id, payload, sort_order, created_at, updated_at FROM folders ORDER BY sort_order, created_at;";

        var records = new List<FolderRecord>();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            records.Add(new FolderRecord(
                SqliteValueReader.ReadGuid(reader, 0),
                SqliteValueReader.ReadBlob(reader, 1),
                reader.GetInt32(2),
                SqliteValueReader.ReadTimestamp(reader, 3),
                SqliteValueReader.ReadTimestamp(reader, 4)));
        }

        return records;
    }

    public async Task InsertAsync(FolderRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO folders (id, payload, sort_order, created_at, updated_at)
            VALUES ($id, $payload, $order, $created, $updated);
            """;

        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(record.Id));
        command.Parameters.AddWithValue("$payload", record.Payload);
        command.Parameters.AddWithValue("$order", record.SortOrder);
        command.Parameters.AddWithValue("$created", SqliteValueReader.ToStorage(record.CreatedAt));
        command.Parameters.AddWithValue("$updated", SqliteValueReader.ToStorage(record.UpdatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(FolderRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE folders
            SET payload = $payload,
                sort_order = $order,
                updated_at = $updated
            WHERE id = $id;
            """;

        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(record.Id));
        command.Parameters.AddWithValue("$payload", record.Payload);
        command.Parameters.AddWithValue("$order", record.SortOrder);
        command.Parameters.AddWithValue("$updated", SqliteValueReader.ToStorage(record.UpdatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM folders WHERE id = $id;";
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(id));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
