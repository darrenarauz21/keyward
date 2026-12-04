using Keyward.Core.Abstractions;
using Keyward.Core.Data.Migrations;
using Keyward.Core.Exceptions;
using Microsoft.Data.Sqlite;

namespace Keyward.Core.Data;

/// <summary>Applies pending migrations inside a transaction and records the schema version.</summary>
public sealed class DatabaseInitializer(ISqliteConnectionFactory connectionFactory) : IDatabaseInitializer
{
    private readonly ISqliteConnectionFactory connectionFactory =
        connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));

    public async Task EnsureCreatedAsync(CancellationToken cancellationToken = default)
    {
        await using SqliteConnection connection = await connectionFactory.OpenAsync(cancellationToken)
            .ConfigureAwait(false);

        int currentVersion = await ReadSchemaVersionAsync(connection, cancellationToken).ConfigureAwait(false);

        if (currentVersion > MigrationCatalog.LatestVersion)
        {
            throw new VaultSchemaException(
                $"The vault was created by a newer version of Keyward (schema {currentVersion}).");
        }

        foreach (Migration migration in MigrationCatalog.All.Where(m => m.Version > currentVersion))
        {
            await ApplyAsync(connection, migration, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<int> ReadSchemaVersionAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task ApplyAsync(
        SqliteConnection connection,
        Migration migration,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (SqliteCommand command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = migration.Script;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (SqliteCommand versionCommand = connection.CreateCommand())
        {
            versionCommand.Transaction = transaction;

            // PRAGMA does not accept parameters; the value comes from a compile-time catalog.
            versionCommand.CommandText = $"PRAGMA user_version = {migration.Version};";
            await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
