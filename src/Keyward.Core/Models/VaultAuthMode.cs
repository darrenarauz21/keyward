namespace Keyward.Core.Models;

/// <summary>How the vault key is unlocked.</summary>
public enum VaultAuthMode
{
    /// <summary>The password of the interactive Windows account, checked with a network logon.</summary>
    WindowsPassword = 0,

    /// <summary>Windows Hello (PIN, fingerprint or face) backed by a hardware protected key pair.</summary>
    WindowsHello = 1,

    /// <summary>A PIN chosen inside the application, for accounts without usable Windows credentials.</summary>
    ApplicationPin = 2,
}

/// <summary>Availability of each authentication method on this machine.</summary>
public sealed record AuthMethodAvailability(
    bool WindowsPasswordAvailable,
    bool WindowsHelloAvailable)
{
    /// <summary>Best method for a first run on this machine.</summary>
    public VaultAuthMode PreferredMode => WindowsPasswordAvailable
        ? VaultAuthMode.WindowsPassword
        : WindowsHelloAvailable
            ? VaultAuthMode.WindowsHello
            : VaultAuthMode.ApplicationPin;
}
