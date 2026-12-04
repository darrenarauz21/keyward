namespace Keyward.Core.Abstractions;

/// <summary>Creates and restores portable, password protected vault archives.</summary>
public interface IVaultBackupService
{
    /// <summary>Writes every entry to <paramref name="destinationPath"/> sealed with <paramref name="passphrase"/>.</summary>
    Task ExportAsync(string destinationPath, ReadOnlyMemory<char> passphrase, CancellationToken cancellationToken = default);

    /// <summary>Reads an archive and merges its entries into the open vault. Returns the number imported.</summary>
    Task<int> ImportAsync(string sourcePath, ReadOnlyMemory<char> passphrase, CancellationToken cancellationToken = default);
}
