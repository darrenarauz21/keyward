namespace Keyward.Core.Models;

/// <summary>
/// Sensitive part of a credential. Every property in this type is encrypted before
/// it reaches the database; it never exists in plaintext at rest.
///
/// Fields added after the first release deserialize to their defaults on older
/// payloads, so extending this type needs no schema migration.
/// </summary>
public sealed class CredentialSecret
{
    public CredentialKind Kind { get; set; } = CredentialKind.Login;

    public string Title { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    /// <summary>The secret itself: a password for a login, the token for an API key.</summary>
    public string Password { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string Notes { get; set; } = string.Empty;

    /// <summary>Base32 TOTP seed. Empty when the entry has no second factor.</summary>
    public string TotpSecret { get; set; } = string.Empty;

    // ------------------------------------------------------------- API key fields

    public DeploymentEnvironment Environment { get; set; } = DeploymentEnvironment.Unspecified;

    /// <summary>Permissions the key carries, as the issuing service words them.</summary>
    public string Scopes { get; set; } = string.Empty;

    public DateTimeOffset? IssuedAt { get; set; }

    /// <summary>Per-entry expiry. Defaults to inheriting the global age threshold.</summary>
    public ExpiryPolicy Expiry { get; set; } = new();

    // These two are deliberately `set` and not `init`. The source generated
    // deserializer builds an object initializer for init-only properties, which means
    // it assigns them even when the JSON does not carry them, overwriting the default
    // with null. Every payload written before these fields existed then came back with
    // null collections. A plain setter is only called when the property is present.

    /// <summary>Retired values, most recent first.</summary>
    public IList<ApiKeyRotation> RotationHistory { get; set; } = new List<ApiKeyRotation>();

    public IList<CustomField> CustomFields { get; set; } = new List<CustomField>();

    public CredentialSecret Clone() => new()
    {
        Kind = Kind,
        Title = Title,
        Username = Username,
        Password = Password,
        Url = Url,
        Notes = Notes,
        TotpSecret = TotpSecret,
        Environment = Environment,
        Scopes = Scopes,
        IssuedAt = IssuedAt,
        Expiry = Expiry.Clone(),
        RotationHistory = RotationHistory.Select(r => r.Clone()).ToList(),
        CustomFields = CustomFields.Select(f => f.Clone()).ToList(),
    };
}

/// <summary>User defined key/value pair stored inside the encrypted payload.</summary>
public sealed class CustomField
{
    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public bool IsProtected { get; set; }

    public CustomField Clone() => new() { Name = Name, Value = Value, IsProtected = IsProtected };
}
