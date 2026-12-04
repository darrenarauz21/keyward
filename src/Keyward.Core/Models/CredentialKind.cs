namespace Keyward.Core.Models;

/// <summary>What an entry represents. Drives which fields the editor shows.</summary>
public enum CredentialKind
{
    /// <summary>User name and password for a service.</summary>
    Login = 0,

    /// <summary>A machine credential: token, API key or client secret.</summary>
    ApiKey = 1,

    /// <summary>Free text with no credential attached.</summary>
    SecureNote = 2,
}

/// <summary>Deployment stage an API key belongs to.</summary>
public enum DeploymentEnvironment
{
    Unspecified = 0,
    Development = 1,
    Staging = 2,
    Production = 3,
}

/// <summary>
/// A retired API key value, kept so a rotation can be traced and so a service still
/// holding the old credential can be recognised.
/// </summary>
public sealed class ApiKeyRotation
{
    public string PreviousValue { get; set; } = string.Empty;

    public DateTimeOffset RetiredAt { get; set; }

    public string Reason { get; set; } = string.Empty;

    public ApiKeyRotation Clone() => new()
    {
        PreviousValue = PreviousValue,
        RetiredAt = RetiredAt,
        Reason = Reason,
    };
}
