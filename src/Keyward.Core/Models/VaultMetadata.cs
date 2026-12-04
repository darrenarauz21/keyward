namespace Keyward.Core.Models;

/// <summary>
/// Single row describing how the data encryption key is protected.
/// Contains no secret material on its own: the wrapped key can only be opened
/// by the matching Windows account together with the configured credential.
/// </summary>
public sealed class VaultMetadata
{
    public required byte[] KeySalt { get; init; }

    public required byte[] WrappedKey { get; set; }

    /// <summary>AES-GCM sealed constant used to verify a successful unwrap.</summary>
    public required byte[] KeyCheck { get; set; }

    public required int KdfIterations { get; set; }

    public required string OwnerSid { get; init; }

    /// <summary>Method the user chose when the vault was created.</summary>
    public required VaultAuthMode AuthMode { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; set; }
}
