namespace Keyward.Core.Models;

/// <summary>
/// A vault entry. Only non-identifying metadata is stored in clear columns so the
/// database can be indexed and sorted without unlocking the vault.
/// </summary>
public sealed class CredentialEntry
{
    public Guid Id { get; init; }

    public Guid? FolderId { get; set; }

    public bool IsFavorite { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Last time the password field changed. Drives the "stale password" audit.</summary>
    public DateTimeOffset PasswordUpdatedAt { get; set; }

    public CredentialSecret Secret { get; set; } = new();
}
