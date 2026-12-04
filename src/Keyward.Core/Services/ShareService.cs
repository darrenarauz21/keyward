using System.Security.Cryptography;
using System.Text.Json;
using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Level 0 sharing: a file sealed to one recipient's public key and signed with the
/// sender's. It travels over whatever channel the team already uses, and no
/// passphrase is exchanged — which is the entire point, because the passphrase was
/// always the weak link in sending someone a .klbk.
/// </summary>
public sealed class ShareService(
    ICredentialService credentialService,
    IContactService contactService,
    IdentityService identityService,
    IShareEventRepository events,
    IClock clock) : IShareService
{
    private readonly ICredentialService credentialService = credentialService;
    private readonly IContactService contactService = contactService;
    private readonly IdentityService identityService = identityService;
    private readonly IShareEventRepository events = events;
    private readonly IClock clock = clock;

    public async Task ExportAsync(
        string destinationPath,
        Guid contactId,
        IReadOnlyList<Guid> credentialIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(credentialIds);

        if (credentialIds.Count == 0)
        {
            throw new ArgumentException("Nothing was selected to share.", nameof(credentialIds));
        }

        Contact contact = await contactService.GetAsync(contactId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Contact {contactId} no longer exists.");

        var document = new ShareDocument { SealedAt = clock.UtcNow, Entries = [] };

        foreach (Guid id in credentialIds)
        {
            CredentialEntry? entry = await credentialService.GetAsync(id, cancellationToken)
                .ConfigureAwait(false);

            if (entry is not null)
            {
                document.Entries.Add(new BackupEntry
                {
                    Id = entry.Id,
                    IsFavorite = entry.IsFavorite,
                    CreatedAt = entry.CreatedAt,
                    UpdatedAt = entry.UpdatedAt,
                    PasswordUpdatedAt = entry.PasswordUpdatedAt,
                    Secret = entry.Secret,
                });
            }
        }

        if (document.Entries.Count == 0)
        {
            throw new InvalidOperationException("None of the selected entries still exist.");
        }

        byte[] file = await SealDocumentAsync(contact, document, cancellationToken).ConfigureAwait(false);

        await File.WriteAllBytesAsync(destinationPath, file, cancellationToken).ConfigureAwait(false);

        // Provenance is recorded only once the file actually exists on disk.
        await RecordSentAsync(document, contact.Id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Seals a bundle without writing it anywhere, for handing straight to a paired
    /// device over the network. Identical bytes to a .klshare file, so the network
    /// path inherits the file path's format and its tests.
    /// </summary>
    internal async Task<byte[]> SealBundleAsync(
        Contact recipient,
        IReadOnlyList<Guid> credentialIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipient);

        ShareDocument document = await BuildDocumentAsync(credentialIds, cancellationToken)
            .ConfigureAwait(false);

        byte[] bundle = await SealDocumentAsync(recipient, document, cancellationToken)
            .ConfigureAwait(false);

        await RecordSentAsync(document, recipient.Id, cancellationToken).ConfigureAwait(false);

        return bundle;
    }

    /// <summary>Opens a bundle that arrived over the network and files the entries.</summary>
    internal async Task<int> OpenBundleAsync(
        byte[] bundle,
        CancellationToken cancellationToken = default)
    {
        ShareFileContents contents = ShareFileFormat.Read(bundle);
        return await ImportContentsAsync(contents, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ShareDocument> BuildDocumentAsync(
        IReadOnlyList<Guid> credentialIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentialIds);

        if (credentialIds.Count == 0)
        {
            throw new ArgumentException("Nothing was selected to share.", nameof(credentialIds));
        }

        var document = new ShareDocument { SealedAt = clock.UtcNow, Entries = [] };

        foreach (Guid id in credentialIds)
        {
            CredentialEntry? entry = await credentialService.GetAsync(id, cancellationToken)
                .ConfigureAwait(false);

            if (entry is not null)
            {
                document.Entries.Add(new BackupEntry
                {
                    Id = entry.Id,
                    IsFavorite = entry.IsFavorite,
                    CreatedAt = entry.CreatedAt,
                    UpdatedAt = entry.UpdatedAt,
                    PasswordUpdatedAt = entry.PasswordUpdatedAt,
                    Secret = entry.Secret,
                });
            }
        }

        if (document.Entries.Count == 0)
        {
            throw new InvalidOperationException("None of the selected entries still exist.");
        }

        return document;
    }

    private async Task<byte[]> SealDocumentAsync(
        Contact recipient,
        ShareDocument document,
        CancellationToken cancellationToken)
    {
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(
            document,
            VaultJsonContext.Default.ShareDocument);

        try
        {
            return await SealAsync(recipient.PublicKeys, plaintext, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private async Task RecordSentAsync(
        ShareDocument document,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        foreach (BackupEntry entry in document.Entries)
        {
            await events.InsertAsync(
                new ShareEventRecord(entry.Id, contactId, (int)ShareDirection.Sent, clock.UtcNow),
                cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<ShareFilePreview> InspectAsync(
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        ShareFileContents contents = await ReadAsync(sourcePath, cancellationToken).ConfigureAwait(false);

        VaultIdentity self = await identityService.GetOrCreateAsync(cancellationToken).ConfigureAwait(false);
        bool isForThisVault = contents.RecipientAgreementKey.AsSpan()
            .SequenceEqual(self.PublicKeys.AgreementKey);

        Contact? known = await FindContactAsync(contents.Message.Sender, cancellationToken)
            .ConfigureAwait(false);

        // The count needs the plaintext, which needs this vault to be the recipient.
        int entryCount = 0;
        DateTimeOffset sealedAt = default;

        if (isForThisVault)
        {
            ShareDocument document = await OpenAsync(contents, cancellationToken).ConfigureAwait(false);
            entryCount = document.Entries.Count;
            sealedAt = document.SealedAt;
        }

        return new ShareFilePreview
        {
            Sender = contents.Message.Sender,
            KnownSender = known,
            Fingerprint = ShareCryptography.PairFingerprint(self.PublicKeys, contents.Message.Sender),
            EntryCount = entryCount,
            SealedAt = sealedAt,
            IsForThisVault = isForThisVault,
        };
    }

    public async Task<int> ImportAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        ShareFileContents contents = await ReadAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        return await ImportContentsAsync(contents, cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> ImportContentsAsync(
        ShareFileContents contents,
        CancellationToken cancellationToken)
    {
        ShareDocument document = await OpenAsync(contents, cancellationToken).ConfigureAwait(false);

        Contact? sender = await FindContactAsync(contents.Message.Sender, cancellationToken)
            .ConfigureAwait(false);

        int imported = 0;

        foreach (BackupEntry entry in document.Entries)
        {
            CredentialEntry created = await credentialService
                .CreateAsync(entry.Secret, folderId: null, cancellationToken)
                .ConfigureAwait(false);

            imported++;

            // Without a known sender there is no one to attribute this to. The entry
            // still arrives; it simply carries no provenance, which is honest.
            if (sender is not null)
            {
                await events.InsertAsync(
                    new ShareEventRecord(
                        created.Id,
                        sender.Id,
                        (int)ShareDirection.Received,
                        clock.UtcNow),
                    cancellationToken).ConfigureAwait(false);
            }
        }

        return imported;
    }

    public async Task<IReadOnlyList<SharedCredential>> GetHistoryAsync(
        CancellationToken cancellationToken = default) =>
        await ResolveAsync(
            await events.GetAllAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SharedCredential>> GetSharedWithAsync(
        Guid contactId,
        CancellationToken cancellationToken = default) =>
        await ResolveAsync(
            await events.GetForContactAsync(contactId, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    private async Task<byte[]> SealAsync(
        IdentityPublicKeys recipient,
        byte[] plaintext,
        CancellationToken cancellationToken)
    {
        // Sealing needs the private seed, so it runs inside the identity service's
        // scope and the seed is wiped the moment it returns.
        return await identityService.UseSeedAsync(
            seed =>
            {
                byte[] associatedData = ShareFileFormat.AssociatedDataFor(
                    IdentityKeys.DerivePublicKeys(seed),
                    recipient.AgreementKey);

                SealedMessage message = ShareCryptography.Seal(seed, recipient, plaintext, associatedData);
                return ShareFileFormat.Write(message, recipient);
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<ShareDocument> OpenAsync(
        ShareFileContents contents,
        CancellationToken cancellationToken)
    {
        byte[] plaintext = await identityService.UseSeedAsync(
            seed => ShareCryptography.Open(seed, contents.Message, contents.AssociatedData),
            cancellationToken).ConfigureAwait(false);

        try
        {
            return JsonSerializer.Deserialize(plaintext, VaultJsonContext.Default.ShareDocument)
                ?? throw new VaultIntegrityException("The share file carries no readable content.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static async Task<ShareFileContents> ReadAsync(string sourcePath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        byte[] file = await File.ReadAllBytesAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        return ShareFileFormat.Read(file);
    }

    private async Task<Contact?> FindContactAsync(
        IdentityPublicKeys sender,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Contact> contacts = await contactService.GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        // Matched on the signing key, which is what the signature actually proves.
        return contacts.FirstOrDefault(
            contact => contact.PublicKeys.SigningKey.AsSpan().SequenceEqual(sender.SigningKey));
    }

    private async Task<IReadOnlyList<SharedCredential>> ResolveAsync(
        IReadOnlyList<ShareEventRecord> records,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Contact> contacts = await contactService.GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        var resolved = new List<SharedCredential>(records.Count);

        foreach (ShareEventRecord record in records)
        {
            CredentialEntry? entry = await credentialService.GetAsync(record.CredentialId, cancellationToken)
                .ConfigureAwait(false);

            if (entry is null)
            {
                continue;
            }

            resolved.Add(new SharedCredential
            {
                Entry = entry,
                Contact = contacts.FirstOrDefault(contact => contact.Id == record.ContactId),
                Direction = (ShareDirection)record.Direction,
                OccurredAt = record.OccurredAt,
            });
        }

        return resolved;
    }
}
