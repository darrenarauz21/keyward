namespace Keyward.Core.Models;

public enum UnlockStatus
{
    Success,

    /// <summary>The password or PIN was rejected.</summary>
    InvalidCredentials,

    /// <summary>Credentials are valid but the stored key was sealed with a previous secret.</summary>
    PasswordRotationRequired,

    /// <summary>The account is locked out, disabled or not allowed to log on.</summary>
    AccountUnavailable,

    /// <summary>The configured method cannot be used on this machine right now.</summary>
    MethodUnavailable,

    /// <summary>The user dismissed the Windows Hello prompt.</summary>
    Cancelled,

    /// <summary>The proposed PIN does not meet the minimum policy.</summary>
    PinRejected,

    /// <summary>No stored recovery code matched the one supplied.</summary>
    InvalidRecoveryCode,

    /// <summary>The vault file exists but belongs to a different Windows account.</summary>
    ForeignVault,

    /// <summary>Stored data failed authentication and cannot be trusted.</summary>
    VaultCorrupted,
}

public sealed record UnlockResult(UnlockStatus Status)
{
    public static UnlockResult Success { get; } = new(UnlockStatus.Success);

    public bool IsSuccess => Status == UnlockStatus.Success;
}

/// <summary>
/// Outcome of creating a vault. The recovery codes are the only copy that will ever
/// exist in plaintext, so the caller must show them before discarding the result.
/// </summary>
public sealed record VaultInitializationResult(UnlockResult Result, RecoveryCodeSet RecoveryCodes)
{
    public bool IsSuccess => Result.IsSuccess;
}
