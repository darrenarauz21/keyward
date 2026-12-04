namespace Keyward.Core.Abstractions;

/// <summary>
/// Holds the data encryption key for the lifetime of an unlocked session.
/// The key never leaves this object as a plain array reference the caller can retain.
/// </summary>
public interface IVaultSession
{
    bool IsUnlocked { get; }

    event EventHandler? StateChanged;

    /// <summary>Runs <paramref name="action"/> with temporary access to the key.</summary>
    T UseKey<T>(Func<ReadOnlyMemory<byte>, T> action);

    void Lock();
}
