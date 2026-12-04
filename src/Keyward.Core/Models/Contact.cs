namespace Keyward.Core.Models;

/// <summary>
/// Someone you can share a secret with. The name and public keys are stored
/// encrypted: who you share with is as revealing as what you share.
/// </summary>
public sealed class Contact
{
    public required Guid Id { get; init; }

    public required string Name { get; set; }

    public required IdentityPublicKeys PublicKeys { get; set; }

    /// <summary>
    /// When the fingerprint was compared out of band. Null means unverified, and an
    /// unverified contact is one an attacker in the middle could be standing in for.
    /// </summary>
    public DateTimeOffset? VerifiedAt { get; set; }

    /// <summary>
    /// The machine's own name when this contact was paired over the network, shown as
    /// a subtitle under the name the user chose. Empty for a contact added from a card.
    /// </summary>
    public string DeviceName { get; set; } = string.Empty;

    /// <summary>When the devices were paired over the network, if they ever were.</summary>
    public DateTimeOffset? PairedAt { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; set; }

    public bool IsVerified => VerifiedAt is not null;

    /// <summary>Paired over the network rather than introduced by an identity card.</summary>
    public bool IsPairedDevice => PairedAt is not null;

    /// <summary>
    /// Identity fingerprint, filled in when the contact is loaded. Used to match a
    /// contact to a beacon on the network, because addresses change and identities do not.
    /// </summary>
    public string Fingerprint { get; set; } = string.Empty;
}

/// <summary>Which way a secret travelled.</summary>
public enum ShareDirection
{
    /// <summary>Sealed by this vault and handed to someone else.</summary>
    Sent = 0,

    /// <summary>Opened by this vault after someone else sealed it.</summary>
    Received = 1,
}

/// <summary>
/// One record of a secret crossing between two vaults. This is what makes the
/// question "what do I have to rotate now that they are gone?" answerable.
/// </summary>
public sealed class ShareEvent
{
    public required Guid CredentialId { get; init; }

    public required Guid ContactId { get; init; }

    public required ShareDirection Direction { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}

/// <summary>An entry that left this vault, paired with who received it.</summary>
public sealed class SharedCredential
{
    public required CredentialEntry Entry { get; init; }

    /// <summary>Null when the contact has since been deleted; the event still counts.</summary>
    public required Contact? Contact { get; init; }

    public required ShareDirection Direction { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
