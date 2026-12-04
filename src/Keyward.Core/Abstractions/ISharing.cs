using Keyward.Core.Models;

namespace Keyward.Core.Abstractions;

/// <summary>This vault's own sharing identity.</summary>
public interface IIdentityService
{
    /// <summary>
    /// Returns the identity, creating it on first use. The seed is sealed under the
    /// vault key, so this needs an unlocked session.
    /// </summary>
    Task<VaultIdentity> GetOrCreateAsync(CancellationToken cancellationToken = default);

    /// <summary>True once an identity exists, without creating one.</summary>
    Task<bool> ExistsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Throws the old identity away and starts a new one. Every contact's fingerprint
    /// changes, so they all drop back to unverified and have to compare again. That
    /// noise is the point: a silent rotation is indistinguishable from an attacker
    /// substituting their own keys.
    /// </summary>
    Task<VaultIdentity> RotateAsync(CancellationToken cancellationToken = default);

    /// <summary>The digits to read aloud when verifying <paramref name="contact"/>.</summary>
    Task<string> GetPairFingerprintAsync(Contact contact, CancellationToken cancellationToken = default);

    /// <summary>
    /// This identity's own digits, for recognising it at a glance. Not the number used
    /// to verify anyone: verification is always pairwise, so it needs both identities.
    /// </summary>
    Task<string> GetOwnFingerprintAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes this vault's public identity to a .klid card to hand to someone.</summary>
    Task ExportCardAsync(string destinationPath, string label, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads someone else's card. The fingerprint it carries is the pair fingerprint
    /// against this vault, so it is already the number both sides will compare.
    /// </summary>
    Task<IdentityCard> ReadCardAsync(string sourcePath, CancellationToken cancellationToken = default);
}

/// <summary>People this vault can share with.</summary>
public interface IContactService
{
    Task<IReadOnlyList<Contact>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<Contact?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Adds a contact from the identity card they sent. Starts unverified.</summary>
    Task<Contact> AddAsync(string name, IdentityPublicKeys publicKeys, CancellationToken cancellationToken = default);

    Task RenameAsync(Guid id, string name, CancellationToken cancellationToken = default);

    /// <summary>Records that the fingerprint was compared out of band and matched.</summary>
    Task MarkVerifiedAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the machine this contact was paired with over the network. The address
    /// is deliberately not stored: it changes with the network, while the identity does
    /// not, so a paired device is found again by matching its beacon fingerprint.
    /// </summary>
    Task SetDeviceAsync(
        Guid id,
        string deviceName,
        DateTimeOffset pairedAt,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Sealing entries to a contact and opening what a contact sent.</summary>
public interface IShareService
{
    /// <summary>
    /// Seals <paramref name="credentialIds"/> to <paramref name="contactId"/> and
    /// writes a .klshare file. Only the holder of that contact's identity seed can
    /// open it; no passphrase is exchanged.
    /// </summary>
    Task ExportAsync(
        string destinationPath,
        Guid contactId,
        IReadOnlyList<Guid> credentialIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a .klshare file without importing it, so the sender can be shown and
    /// confirmed before anything enters the vault.
    /// </summary>
    Task<ShareFilePreview> InspectAsync(string sourcePath, CancellationToken cancellationToken = default);

    /// <summary>Imports a previously inspected file, returning how many entries arrived.</summary>
    Task<int> ImportAsync(string sourcePath, CancellationToken cancellationToken = default);

    /// <summary>Everything that has crossed between this vault and other people.</summary>
    Task<IReadOnlyList<SharedCredential>> GetHistoryAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// What was ever sent to <paramref name="contactId"/>: the rotation list for the
    /// day that person leaves the team.
    /// </summary>
    Task<IReadOnlyList<SharedCredential>> GetSharedWithAsync(
        Guid contactId,
        CancellationToken cancellationToken = default);
}

/// <summary>What a .klshare file says about itself before it is imported.</summary>
public sealed class ShareFilePreview
{
    public required IdentityPublicKeys Sender { get; init; }

    /// <summary>The matching contact, or null when the sender is a stranger.</summary>
    public required Contact? KnownSender { get; init; }

    /// <summary>Digits to compare with the sender out of band before trusting the file.</summary>
    public required string Fingerprint { get; init; }

    public required int EntryCount { get; init; }

    public required DateTimeOffset SealedAt { get; init; }

    /// <summary>False when the file was sealed to a different identity than this vault's.</summary>
    public required bool IsForThisVault { get; init; }
}
