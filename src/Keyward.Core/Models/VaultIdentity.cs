namespace Keyward.Core.Models;

/// <summary>
/// The public half of an identity: what you hand to someone else so they can seal a
/// secret to you, and what they verify you by. Both keys are P-256 points in the
/// uncompressed SEC1 form, 65 bytes each.
/// </summary>
public sealed class IdentityPublicKeys
{
    /// <summary>Verifies signatures made by this identity.</summary>
    public required byte[] SigningKey { get; init; }

    /// <summary>The other half of the key agreement when sealing a message to this identity.</summary>
    public required byte[] AgreementKey { get; init; }

    public IdentityPublicKeys Clone() => new()
    {
        SigningKey = (byte[])SigningKey.Clone(),
        AgreementKey = (byte[])AgreementKey.Clone(),
    };
}

/// <summary>A message sealed to one recipient and signed by its sender.</summary>
public sealed class SealedMessage
{
    public required IdentityPublicKeys Sender { get; init; }

    /// <summary>Fresh for every message, which is what makes rotating a session free.</summary>
    public required byte[] EphemeralKey { get; init; }

    public required byte[] Ciphertext { get; init; }

    /// <summary>Over the ciphertext, so the sender is bound to this exact message.</summary>
    public required byte[] Signature { get; init; }
}

/// <summary>This vault's own identity, ready to show and to export.</summary>
public sealed class VaultIdentity
{
    public required IdentityPublicKeys PublicKeys { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>An identity card read from disk, before it becomes a contact.</summary>
public sealed class IdentityCard
{
    /// <summary>How the sender named themselves. A hint, never proof of who they are.</summary>
    public required string Label { get; init; }

    public required IdentityPublicKeys PublicKeys { get; init; }

    /// <summary>Digits to compare with them out of band before trusting the card.</summary>
    public required string Fingerprint { get; init; }
}
