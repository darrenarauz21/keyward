using Microsoft.Data.Sqlite;

namespace Keyward.Core.Abstractions;

/// <summary>Creates open connections to the local vault database.</summary>
public interface ISqliteConnectionFactory
{
    string DatabasePath { get; }

    bool DatabaseExists { get; }

    Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken = default);
}

/// <summary>Applies pending schema migrations.</summary>
public interface IDatabaseInitializer
{
    Task EnsureCreatedAsync(CancellationToken cancellationToken = default);
}
