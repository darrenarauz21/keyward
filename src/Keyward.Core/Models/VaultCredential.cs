namespace Keyward.Core.Models;

/// <summary>
/// Everything the vault needs to unlock, independent of the chosen method.
/// <see cref="Secret"/> is empty for Windows Hello, which supplies its own key material.
/// </summary>
public sealed record VaultCredential(VaultAuthMode Mode, ReadOnlyMemory<char> Secret)
{
    public static VaultCredential WindowsPassword(ReadOnlyMemory<char> password) =>
        new(VaultAuthMode.WindowsPassword, password);

    public static VaultCredential WindowsHello() =>
        new(VaultAuthMode.WindowsHello, ReadOnlyMemory<char>.Empty);

    public static VaultCredential ApplicationPin(ReadOnlyMemory<char> pin) =>
        new(VaultAuthMode.ApplicationPin, pin);
}

/// <summary>Constraints applied to an application PIN.</summary>
public static class PinPolicy
{
    public const int MinimumLength = 6;

    public const int MaximumLength = 64;

    /// <summary>Rejects trivial PINs such as repeated or consecutive characters.</summary>
    public static bool IsAcceptable(ReadOnlySpan<char> pin)
    {
        if (pin.Length < MinimumLength || pin.Length > MaximumLength)
        {
            return false;
        }

        bool allSame = true;
        bool ascending = true;
        bool descending = true;

        for (int i = 1; i < pin.Length; i++)
        {
            allSame &= pin[i] == pin[0];
            ascending &= pin[i] == pin[i - 1] + 1;
            descending &= pin[i] == pin[i - 1] - 1;
        }

        return !allSame && !ascending && !descending;
    }
}
