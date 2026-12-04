using Keyward.Core.Abstractions;
using Microsoft.Data.Sqlite;

namespace Keyward.Core.Data;

/// <summary>
/// Stores one row per issued recovery code. The code itself is never persisted:
/// only a salt and the vault key sealed with a key derived from that code.
/// </summary>
public sealed class RecoveryCodeRepository(ISqliteConnectionFactory connectionFactory) : IRecoveryCodeRepository
{
    private readonly ISqliteConnectionFactory connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public async Task<IReadOnlyList<RecoveryCodeRecord>> GetUnusedAsync(
        CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT id, salt, sealed_key FROM recovery_codes WHERE used_at IS NULL ORDER BY id;";

        var records = new List<RecoveryCodeRecord>();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            records.Add(new RecoveryCodeRecord(
                reader.GetInt64(0),
                SqliteValueReader.ReadBlob(reader, 1),
                SqliteValueReader.ReadBlob(reader, 2)));
        }

        return records;
    }

    public async Task ReplaceAllAsync(
        IReadOnlyList<RecoveryCodeSeed> seeds,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(seeds);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteTransaction transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (SqliteCommand purge = connection.CreateCommand())
        {
            purge.Transaction = transaction;
            purge.CommandText = "DELETE FROM recovery_codes;";
            await purge.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (RecoveryCodeSeed seed in seeds)
        {
            await using SqliteCommand insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO recovery_codes (salt, sealed_key, created_at, used_at)
                VALUES ($salt, $sealed, $created, NULL);
                """;

            insert.Parameters.AddWithValue("$salt", seed.Salt);
            insert.Parameters.AddWithValue("$sealed", seed.SealedKey);
            insert.Parameters.AddWithValue("$created", SqliteValueReader.ToStorage(createdAt));

            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkUsedAsync(long id, DateTimeOffset usedAt, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE recovery_codes SET used_at = $used WHERE id = $id;";
        command.Parameters.AddWithValue("$used", SqliteValueReader.ToStorage(usedAt));
        command.Parameters.AddWithValue("$id", id);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> CountUnusedAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(1) FROM recovery_codes WHERE used_at IS NULL;";
        object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture);
    }
}
