namespace Keyward.Core.Data.Migrations;

/// <summary>
/// Ordered, immutable list of schema migrations. Append new entries only; never
/// edit an existing script once it has shipped.
/// </summary>
internal static class MigrationCatalog
{
    internal static IReadOnlyList<Migration> All { get; } =
    [
        new Migration(1, InitialSchema),
        new Migration(2, TrashRetention),
        new Migration(3, SharingIdentity),
    ];

    internal static int LatestVersion => All[^1].Version;

    private const string InitialSchema =
        """
        CREATE TABLE vault_metadata (
            id                INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
            key_salt          BLOB    NOT NULL,
            wrapped_key       BLOB    NOT NULL,
            key_check         BLOB    NOT NULL,
            kdf_iterations    INTEGER NOT NULL,
            owner_sid         TEXT    NOT NULL,
            auth_mode         INTEGER NOT NULL DEFAULT 0,
            created_at        TEXT    NOT NULL,
            updated_at        TEXT    NOT NULL
        );

        CREATE TABLE recovery_codes (
            id           INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            salt         BLOB    NOT NULL,
            sealed_key   BLOB    NOT NULL,
            created_at   TEXT    NOT NULL,
            used_at      TEXT    NULL
        );

        CREATE INDEX ix_recovery_codes_unused ON recovery_codes (used_at);

        CREATE TABLE folders (
            id          TEXT    NOT NULL PRIMARY KEY,
            payload     BLOB    NOT NULL,
            sort_order  INTEGER NOT NULL DEFAULT 0,
            created_at  TEXT    NOT NULL,
            updated_at  TEXT    NOT NULL
        );

        CREATE TABLE credentials (
            id                   TEXT    NOT NULL PRIMARY KEY,
            folder_id            TEXT    NULL REFERENCES folders (id) ON DELETE SET NULL,
            is_favorite          INTEGER NOT NULL DEFAULT 0,
            payload              BLOB    NOT NULL,
            created_at           TEXT    NOT NULL,
            updated_at           TEXT    NOT NULL,
            password_updated_at  TEXT    NOT NULL
        );

        CREATE INDEX ix_credentials_folder ON credentials (folder_id);
        CREATE INDEX ix_credentials_updated ON credentials (updated_at DESC);

        CREATE TABLE settings (
            key    TEXT NOT NULL PRIMARY KEY,
            value  TEXT NOT NULL
        );
        """;

    /// <summary>
    /// Soft delete. A deleted entry keeps its encrypted payload and stays in place so
    /// it can be restored; only the timestamp distinguishes it. The partial index
    /// covers the trash listing without weighing on the far more common live queries.
    /// </summary>
    private const string TrashRetention =
        """
        ALTER TABLE credentials ADD COLUMN deleted_at TEXT NULL;

        CREATE INDEX ix_credentials_deleted ON credentials (deleted_at)
            WHERE deleted_at IS NOT NULL;
        """;

    /// <summary>
    /// Sharing between colleagues. The identity seed is sealed under the vault key,
    /// like every other secret here. A contact's name and public keys live inside an
    /// encrypted payload too: who you share with is as revealing as what you share.
    ///
    /// share_events deliberately has no foreign key to contacts. Deleting a contact
    /// must not erase the record of what they were sent, because that record is
    /// exactly what tells you which secrets to rotate once they are gone.
    /// </summary>
    private const string SharingIdentity =
        """
        CREATE TABLE identity (
            id          INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
            seed        BLOB    NOT NULL,
            created_at  TEXT    NOT NULL
        );

        CREATE TABLE contacts (
            id           TEXT    NOT NULL PRIMARY KEY,
            payload      BLOB    NOT NULL,
            verified_at  TEXT    NULL,
            created_at   TEXT    NOT NULL,
            updated_at   TEXT    NOT NULL
        );

        CREATE TABLE share_events (
            id             INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            credential_id  TEXT    NOT NULL REFERENCES credentials (id) ON DELETE CASCADE,
            contact_id     TEXT    NOT NULL,
            direction      INTEGER NOT NULL,
            occurred_at    TEXT    NOT NULL
        );

        CREATE INDEX ix_share_events_credential ON share_events (credential_id);
        CREATE INDEX ix_share_events_contact ON share_events (contact_id);
        """;
}

/// <summary>A single forward-only schema change.</summary>
internal sealed record Migration(int Version, string Script);
