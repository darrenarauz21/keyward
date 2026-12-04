namespace Keyward.Core.Configuration;

/// <summary>
/// Resolves the on-disk locations used by the application. Everything lives under
/// the roaming-free local profile so the encrypted database never leaves the machine.
/// </summary>
public sealed class VaultPaths
{
    private const string FolderName = "Keyward";
    private const string DatabaseFileName = "keyward.db";

    /// <summary>
    /// Names used before the 1.4.0 rename from KeyLocker. A vault created under them
    /// keeps being opened where it already sits: the rename must never strand what is,
    /// for most users, the only copy of their passwords. Nothing is moved or copied,
    /// so an interrupted upgrade cannot leave the vault half-migrated.
    /// </summary>
    private const string LegacyFolderName = "KeyLocker";
    private const string LegacyDatabaseFileName = "keylocker.db";

    public VaultPaths()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string root = Path.Combine(localAppData, FolderName);
        string legacyRoot = Path.Combine(localAppData, LegacyFolderName);
        string legacyDatabase = Path.Combine(legacyRoot, LegacyDatabaseFileName);

        // A Keyward folder always wins, so a fresh install is never dragged back to the
        // old location, and a user who has already migrated is not sent looking for it.
        if (!Directory.Exists(root) && File.Exists(legacyDatabase))
        {
            RootDirectory = legacyRoot;
            DatabasePath = legacyDatabase;
        }
        else
        {
            RootDirectory = root;
            DatabasePath = Path.Combine(root, DatabaseFileName);
        }
    }

    public VaultPaths(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        RootDirectory = rootDirectory;

        // An explicit root is either a test fixture or a deliberate relocation, so the
        // legacy name is honoured only when that is the database actually sitting there.
        string database = Path.Combine(rootDirectory, DatabaseFileName);
        string legacyDatabase = Path.Combine(rootDirectory, LegacyDatabaseFileName);

        DatabasePath = !File.Exists(database) && File.Exists(legacyDatabase) ? legacyDatabase : database;
    }

    public string RootDirectory { get; }

    public string DatabasePath { get; }

    public string BackupsDirectory => Path.Combine(RootDirectory, "Backups");

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(BackupsDirectory);
    }
}
