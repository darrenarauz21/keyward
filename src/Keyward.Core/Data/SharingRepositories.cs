using Keyward.Core.Abstractions;
using Microsoft.Data.Sqlite;

namespace Keyward.Core.Data;

/// <summary>Persists the sealed identity seed. There is never more than one row.</summary>
public sealed class IdentityRepository(ISqliteConnectionFactory connectionFactory) : IIdentityRepository
{
    private readonly ISqliteConnectionFactory connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public async Task<IdentityRecord?> GetAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT seed, created_at FROM identity WHERE id = 1;";

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? new IdentityRecord(
                SqliteValueReader.ReadBlob(reader, 0),
                SqliteValueReader.ReadTimestamp(reader, 1))
            : null;
    }

    public async Task SaveAsync(IdentityRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO identity (id, seed, created_at) VALUES (1, $seed, $created)
            ON CONFLICT (id) DO UPDATE SET seed = excluded.seed, created_at = excluded.created_at;
            """;

        command.Parameters.AddWithValue("$seed", record.Seed);
        command.Parameters.AddWithValue("$created", SqliteValueReader.ToStorage(record.CreatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Persists contacts. Names and public keys stay inside the opaque payload.</summary>
public sealed class ContactRepository(ISqliteConnectionFactory connectionFactory) : IContactRepository
{
    private const string SelectColumns = "id, payload, verified_at, created_at, updated_at";

    private readonly ISqliteConnectionFactory connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public async Task<IReadOnlyList<ContactRecord>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM contacts ORDER BY created_at;";

        var records = new List<ContactRecord>();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            records.Add(Map(reader));
        }

        return records;
    }

    public async Task<ContactRecord?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM contacts WHERE id = $id;";
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(id));

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Map(reader) : null;
    }

    public async Task InsertAsync(ContactRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO contacts (id, payload, verified_at, created_at, updated_at)
            VALUES ($id, $payload, $verified, $created, $updated);
            """;

        Bind(command, record);
        command.Parameters.AddWithValue("$created", SqliteValueReader.ToStorage(record.CreatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(ContactRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE contacts
            SET payload = $payload, verified_at = $verified, updated_at = $updated
            WHERE id = $id;
            """;

        Bind(command, record);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM contacts WHERE id = $id;";
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(id));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearVerificationAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE contacts SET verified_at = NULL;";

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void Bind(SqliteCommand command, ContactRecord record)
    {
        command.Parameters.AddWithValue("$id", SqliteValueReader.ToStorage(record.Id));
        command.Parameters.AddWithValue("$payload", record.Payload);
        command.Parameters.AddWithValue(
            "$verified",
            record.VerifiedAt is { } verified ? SqliteValueReader.ToStorage(verified) : DBNull.Value);
        command.Parameters.AddWithValue("$updated", SqliteValueReader.ToStorage(record.UpdatedAt));
    }

    private static ContactRecord Map(SqliteDataReader reader) => new(
        SqliteValueReader.ReadGuid(reader, 0),
        SqliteValueReader.ReadBlob(reader, 1),
        SqliteValueReader.ReadNullableTimestamp(reader, 2),
        SqliteValueReader.ReadTimestamp(reader, 3),
        SqliteValueReader.ReadTimestamp(reader, 4));
}

/// <summary>Append-only record of what crossed between this vault and other people.</summary>
public sealed class ShareEventRepository(ISqliteConnectionFactory connectionFactory) : IShareEventRepository
{
    private const string SelectColumns = "credential_id, contact_id, direction, occurred_at";

    private readonly ISqliteConnectionFactory connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public Task<IReadOnlyList<ShareEventRecord>> GetAllAsync(CancellationToken cancellationToken = default) =>
        QueryAsync($"SELECT {SelectColumns} FROM share_events ORDER BY occurred_at DESC;", null, cancellationToken);

    public Task<IReadOnlyList<ShareEventRecord>> GetForContactAsync(
        Guid contactId,
        CancellationToken cancellationToken = default) =>
        QueryAsync(
            $"SELECT {SelectColumns} FROM share_events WHERE contact_id = $contact ORDER BY occurred_at DESC;",
            contactId,
            cancellationToken);

    public async Task InsertAsync(ShareEventRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO share_events (credential_id, contact_id, direction, occurred_at)
            VALUES ($credential, $contact, $direction, $occurred);
            """;

        command.Parameters.AddWithValue("$credential", SqliteValueReader.ToStorage(record.CredentialId));
        command.Parameters.AddWithValue("$contact", SqliteValueReader.ToStorage(record.ContactId));
        command.Parameters.AddWithValue("$direction", record.Direction);
        command.Parameters.AddWithValue("$occurred", SqliteValueReader.ToStorage(record.OccurredAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ShareEventRecord>> QueryAsync(
        string sql,
        Guid? contactId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;

        if (contactId is { } id)
        {
            command.Parameters.AddWithValue("$contact", SqliteValueReader.ToStorage(id));
        }

        var records = new List<ShareEventRecord>();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            records.Add(new ShareEventRecord(
                SqliteValueReader.ReadGuid(reader, 0),
                SqliteValueReader.ReadGuid(reader, 1),
                reader.GetInt32(2),
                SqliteValueReader.ReadTimestamp(reader, 3)));
        }

        return records;
    }
}
