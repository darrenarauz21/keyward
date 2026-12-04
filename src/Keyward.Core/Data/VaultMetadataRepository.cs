using System.Globalization;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;
using Microsoft.Data.Sqlite;

namespace Keyward.Core.Data;

/// <summary>Single-row repository holding the sealed data encryption key.</summary>
public sealed class VaultMetadataRepository(ISqliteConnectionFactory connectionFactory) : IVaultMetadataRepository
{
    private readonly ISqliteConnectionFactory connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public async Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(1) FROM vault_metadata WHERE id = 1;";
        object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt64(result, CultureInfo.InvariantCulture) > 0;
    }

    public async Task<VaultMetadata?> GetAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT key_salt, wrapped_key, key_check, kdf_iterations, owner_sid, auth_mode, created_at, updated_at
            FROM vault_metadata
            WHERE id = 1;
            """;

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new VaultMetadata
        {
            KeySalt = SqliteValueReader.ReadBlob(reader, 0),
            WrappedKey = SqliteValueReader.ReadBlob(reader, 1),
            KeyCheck = SqliteValueReader.ReadBlob(reader, 2),
            KdfIterations = reader.GetInt32(3),
            OwnerSid = reader.GetString(4),
            AuthMode = (VaultAuthMode)reader.GetInt32(5),
            CreatedAt = SqliteValueReader.ReadTimestamp(reader, 6),
            UpdatedAt = SqliteValueReader.ReadTimestamp(reader, 7),
        };
    }

    public async Task InsertAsync(VaultMetadata metadata, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO vault_metadata
                (id, key_salt, wrapped_key, key_check, kdf_iterations, owner_sid, auth_mode, created_at, updated_at)
            VALUES
                (1, $salt, $wrapped, $check, $iterations, $sid, $mode, $created, $updated);
            """;

        command.Parameters.AddWithValue("$salt", metadata.KeySalt);
        command.Parameters.AddWithValue("$wrapped", metadata.WrappedKey);
        command.Parameters.AddWithValue("$check", metadata.KeyCheck);
        command.Parameters.AddWithValue("$iterations", metadata.KdfIterations);
        command.Parameters.AddWithValue("$sid", metadata.OwnerSid);
        command.Parameters.AddWithValue("$mode", (int)metadata.AuthMode);
        command.Parameters.AddWithValue("$created", SqliteValueReader.ToStorage(metadata.CreatedAt));
        command.Parameters.AddWithValue("$updated", SqliteValueReader.ToStorage(metadata.UpdatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(VaultMetadata metadata, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE vault_metadata
            SET wrapped_key = $wrapped,
                key_check = $check,
                kdf_iterations = $iterations,
                auth_mode = $mode,
                updated_at = $updated
            WHERE id = 1;
            """;

        command.Parameters.AddWithValue("$wrapped", metadata.WrappedKey);
        command.Parameters.AddWithValue("$check", metadata.KeyCheck);
        command.Parameters.AddWithValue("$iterations", metadata.KdfIterations);
        command.Parameters.AddWithValue("$mode", (int)metadata.AuthMode);
        command.Parameters.AddWithValue("$updated", SqliteValueReader.ToStorage(metadata.UpdatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
