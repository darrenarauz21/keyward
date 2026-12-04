using System.Text.Json.Serialization;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Source generated serialization for everything written inside an encrypted payload.
/// Keeps the app trim friendly and avoids reflection at runtime.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(CredentialSecret))]
[JsonSerializable(typeof(FolderPayload))]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(PasswordGeneratorOptions))]
[JsonSerializable(typeof(BackupDocument))]
[JsonSerializable(typeof(ContactPayload))]
[JsonSerializable(typeof(ShareDocument))]
[JsonSerializable(typeof(IdentityCardDocument))]
[JsonSerializable(typeof(LanAnnouncementDocument))]
[JsonSerializable(typeof(PairingGreetingDocument))]
internal sealed partial class VaultJsonContext : JsonSerializerContext
{
}

/// <summary>Encrypted portion of a folder row.</summary>
internal sealed class FolderPayload
{
    public string Name { get; set; } = string.Empty;

    public string Glyph { get; set; } = string.Empty;
}

/// <summary>Plaintext shape of an exported archive before it is sealed with the passphrase.</summary>
internal sealed class BackupDocument
{
    public int FormatVersion { get; set; } = 1;

    public DateTimeOffset ExportedAt { get; set; }

    public List<BackupEntry> Entries { get; set; } = [];
}

internal sealed class BackupEntry
{
    public Guid Id { get; set; }

    public bool IsFavorite { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset PasswordUpdatedAt { get; set; }

    public CredentialSecret Secret { get; set; } = new();
}

/// <summary>Encrypted portion of a contact row: who they are and how to reach them.</summary>
internal sealed class ContactPayload
{
    public string Name { get; set; } = string.Empty;

    public byte[] SigningKey { get; set; } = [];

    public byte[] AgreementKey { get; set; } = [];

    /// <summary>Machine name, when this contact was paired over the network.</summary>
    public string DeviceName { get; set; } = string.Empty;

    public DateTimeOffset? PairedAt { get; set; }
}

/// <summary>Plaintext shape of a .klshare file before it is sealed to the recipient.</summary>
internal sealed class ShareDocument
{
    public int FormatVersion { get; set; } = 1;

    public DateTimeOffset SealedAt { get; set; }

    /// <summary>How the sender names themselves, as a hint. Never trusted for identity.</summary>
    public string SenderLabel { get; set; } = string.Empty;

    public List<BackupEntry> Entries { get; set; } = [];
}

/// <summary>
/// On-disk shape of a .klid identity card: the public half of an identity plus a
/// label. Deliberately plain and unsigned — it is all public, and a card swapped in
/// transit is exactly what comparing the fingerprint out of band catches.
/// </summary>
internal sealed class IdentityCardDocument
{
    public int FormatVersion { get; set; } = 1;

    public string Label { get; set; } = string.Empty;

    public byte[] SigningKey { get; set; } = [];

    public byte[] AgreementKey { get; set; } = [];
}

/// <summary>Wire shape of a discovery beacon.</summary>
internal sealed class LanAnnouncementDocument
{
    public string DeviceName { get; set; } = string.Empty;

    public int Port { get; set; }

    public string Fingerprint { get; set; } = string.Empty;
}

/// <summary>Wire shape of the opening message of a pairing.</summary>
internal sealed class PairingGreetingDocument
{
    public string DeviceName { get; set; } = string.Empty;

    public byte[] SigningKey { get; set; } = [];

    public byte[] AgreementKey { get; set; } = [];

    public byte[] Ephemeral { get; set; } = [];
}
