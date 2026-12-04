using Keyward.Core.Configuration;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// Guards the 1.4.0 KeyLocker to Keyward rename. A regression here does not fail
/// loudly: it silently points the application at an empty vault while the user's
/// real one still sits under the old name.
/// </summary>
public sealed class VaultPathsTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public VaultPathsTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void EmptyDirectory_UsesTheCurrentDatabaseName()
    {
        var paths = new VaultPaths(root);

        Assert.Equal(Path.Combine(root, "keyward.db"), paths.DatabasePath);
    }

    [Fact]
    public void LegacyDatabase_IsOpenedWhereItAlreadySits()
    {
        string legacy = Path.Combine(root, "keylocker.db");
        File.WriteAllText(legacy, "vault");

        var paths = new VaultPaths(root);

        Assert.Equal(legacy, paths.DatabasePath);
    }

    [Fact]
    public void CurrentDatabase_WinsWhenBothNamesArePresent()
    {
        File.WriteAllText(Path.Combine(root, "keylocker.db"), "stale");
        File.WriteAllText(Path.Combine(root, "keyward.db"), "vault");

        var paths = new VaultPaths(root);

        Assert.Equal(Path.Combine(root, "keyward.db"), paths.DatabasePath);
    }

    [Fact]
    public void LegacyDatabase_IsNeverMovedOrCopied()
    {
        string legacy = Path.Combine(root, "keylocker.db");
        File.WriteAllText(legacy, "vault");

        _ = new VaultPaths(root);

        Assert.True(File.Exists(legacy));
        Assert.False(File.Exists(Path.Combine(root, "keyward.db")));
    }

    [Fact]
    public void BackupsDirectory_HangsOffTheResolvedRoot()
    {
        var paths = new VaultPaths(root);

        Assert.Equal(Path.Combine(root, "Backups"), paths.BackupsDirectory);
    }
}
