namespace Keyward.Core.Exceptions;

/// <summary>Base type for every recoverable vault error surfaced to the UI.</summary>
public class VaultException : Exception
{
    public VaultException(string errorCode, string message)
        : base(message) => ErrorCode = errorCode;

    public VaultException(string errorCode, string message, Exception innerException)
        : base(message, innerException) => ErrorCode = errorCode;

    /// <summary>Stable identifier the presentation layer maps to a localized string.</summary>
    public string ErrorCode { get; }
}

/// <summary>Thrown when an operation requires an unlocked vault.</summary>
public sealed class VaultLockedException() : VaultException(
    "VaultLocked",
    "The vault is locked. Unlock it before performing this operation.")
{
}

/// <summary>Thrown when stored ciphertext fails authentication.</summary>
public sealed class VaultIntegrityException : VaultException
{
    public VaultIntegrityException(string message)
        : base("VaultIntegrity", message)
    {
    }

    public VaultIntegrityException(string message, Exception innerException)
        : base("VaultIntegrity", message, innerException)
    {
    }
}

/// <summary>Thrown when the database schema is newer than this build understands.</summary>
public sealed class VaultSchemaException(string message) : VaultException("VaultSchema", message)
{
}
