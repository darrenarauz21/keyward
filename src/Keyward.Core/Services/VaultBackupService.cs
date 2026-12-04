using System.Security.Cryptography;
using System.Text.Json;
using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Portable archive format, independent from the Windows account:
/// [magic:8]["KLBK0001"][salt:32][iterations:4 LE][sealed payload].
/// The payload is AES-256-GCM sealed with a key derived from the user supplied
/// passphrase, so an archive can be restored on another machine.
/// </summary>
public sealed class VaultBackupService(
    ICredentialService credentialService,
    IKeyDerivationService keyDerivation,
    IPayloadProtector payloadProtector,
    IClock clock) : IVaultBackupService
{
    private static ReadOnlySpan<byte> Magic => "KLBK0001"u8;

    // Renamed to Keyward in 1.4.0, but this literal must NOT follow. It is a
    // cryptographic domain separator sealed into every vault written by 1.3.x and
    // earlier; changing it makes that data permanently undecryptable.
    private static ReadOnlySpan<byte> ArchiveAssociatedData => "keylocker.backup.v1"u8;

    private const int MinimumPassphraseLength = 12;

    private readonly ICredentialService credentialService = credentialService;
    private readonly IKeyDerivationService keyDerivation = keyDerivation;
    private readonly IPayloadProtector payloadProtector = payloadProtector;
    private readonly IClock clock = clock;

    public async Task ExportAsync(
        string destinationPath,
        ReadOnlyMemory<char> passphrase,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        EnsurePassphraseStrength(passphrase.Span);

        IReadOnlyList<CredentialEntry> entries = await credentialService.GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        var document = new BackupDocument
        {
            ExportedAt = clock.UtcNow,
            Entries = [.. entries.Select(entry => new BackupEntry
            {
                Id = entry.Id,
                IsFavorite = entry.IsFavorite,
                CreatedAt = entry.CreatedAt,
                UpdatedAt = entry.UpdatedAt,
                PasswordUpdatedAt = entry.PasswordUpdatedAt,
                Secret = entry.Secret,
            })],
        };

        byte[] salt = SecureRandom.GetBytes(CryptoConstants.SaltSizeBytes);
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(document, VaultJsonContext.Default.BackupDocument);
        byte[] key = keyDerivation.Derive(
            passphrase.Span,
            salt,
            CryptoConstants.BackupKdfIterations,
            CryptoConstants.KeySizeBytes);

        try
        {
            byte[] sealedPayload = payloadProtector.Encrypt(key, plaintext, ArchiveAssociatedData);

            string? directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var stream = new FileStream(
                destinationPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None);

            await stream.WriteAsync(Magic.ToArray(), cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(salt, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(
                BitConverter.GetBytes(CryptoConstants.BackupKdfIterations),
                cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(sealedPayload, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public async Task<int> ImportAsync(
        string sourcePath,
        ReadOnlyMemory<char> passphrase,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("The archive was not found.", sourcePath);
        }

        byte[] content = await File.ReadAllBytesAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        int headerSize = Magic.Length + CryptoConstants.SaltSizeBytes + sizeof(int);

        if (content.Length <= headerSize || !content.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            throw new VaultIntegrityException("The file is not a Keyward archive.");
        }

        byte[] salt = content.AsSpan(Magic.Length, CryptoConstants.SaltSizeBytes).ToArray();
        int iterations = BitConverter.ToInt32(content, Magic.Length + CryptoConstants.SaltSizeBytes);

        if (iterations is < 10_000 or > 5_000_000)
        {
            throw new VaultIntegrityException("The archive declares an unsupported work factor.");
        }

        byte[] key = keyDerivation.Derive(passphrase.Span, salt, iterations, CryptoConstants.KeySizeBytes);
        byte[]? plaintext = null;

        try
        {
            plaintext = payloadProtector.Decrypt(
                key,
                content.AsSpan(headerSize),
                ArchiveAssociatedData);

            BackupDocument? document = JsonSerializer.Deserialize(
                plaintext,
                VaultJsonContext.Default.BackupDocument);

            if (document is null)
            {
                throw new VaultIntegrityException("The archive payload could not be read.");
            }

            int imported = 0;
            foreach (BackupEntry entry in document.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await credentialService.CreateAsync(entry.Secret, null, cancellationToken).ConfigureAwait(false);
                imported++;
            }

            return imported;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);

            if (plaintext is not null)
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
    }

    private static void EnsurePassphraseStrength(ReadOnlySpan<char> passphrase)
    {
        if (passphrase.Length < MinimumPassphraseLength)
        {
            throw new ArgumentException(
                $"The archive passphrase must be at least {MinimumPassphraseLength} characters.",
                nameof(passphrase));
        }
    }
}
