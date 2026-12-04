using Keyward.Core.Abstractions;
using Keyward.Core.Configuration;
using Microsoft.Data.Sqlite;

namespace Keyward.Core.Data;

/// <summary>
/// Opens connections to the local database file. Write-ahead logging keeps the UI
/// responsive while a background save is in flight; foreign keys are enforced per
/// connection because SQLite disables them by default.
/// </summary>
public sealed class SqliteConnectionFactory : ISqliteConnectionFactory
{
    private readonly string connectionString;

    public SqliteConnectionFactory(VaultPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        paths.EnsureDirectories();
        DatabasePath = paths.DatabasePath;

        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            Pooling = true,
            ForeignKeys = true,
        }.ToString();
    }

    public string DatabasePath { get; }

    public bool DatabaseExists => File.Exists(DatabasePath);

    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ApplyPragmasAsync(connection, cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task ApplyPragmasAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = FULL;
            PRAGMA foreign_keys = ON;
            PRAGMA temp_store = MEMORY;
            """;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
