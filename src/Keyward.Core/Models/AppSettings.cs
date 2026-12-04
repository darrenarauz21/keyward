namespace Keyward.Core.Models;

/// <summary>User preferences persisted in the vault database.</summary>
public sealed class AppSettings
{
    public int AutoLockMinutes { get; set; } = 5;

    public int ClipboardClearSeconds { get; set; } = 20;

    public bool LockOnSessionLock { get; set; } = true;

    /// <summary>BCP-47 tag, or empty to follow the Windows display language.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>One of: Default, Light, Dark.</summary>
    public string Theme { get; set; } = "Default";

    public bool EnableAnimations { get; set; } = true;

    public int PasswordAgeWarningDays { get; set; } = 365;

    public PasswordGeneratorOptions GeneratorDefaults { get; set; } = new();
}
