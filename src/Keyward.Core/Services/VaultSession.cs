using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;

namespace Keyward.Core.Services;

/// <summary>
/// Holds the data encryption key while the vault is unlocked. The key is zeroed
/// the moment the session is locked, and every consumer borrows it for the
/// duration of a single call.
/// </summary>
public sealed class VaultSession : IVaultSession, IDisposable
{
    private readonly Lock gate = new();
    private SecureBuffer? key;

    public bool IsUnlocked
    {
        get
        {
            lock (gate)
            {
                return key is { IsDisposed: false };
            }
        }
    }

    public event EventHandler? StateChanged;

    /// <summary>Takes ownership of <paramref name="dataEncryptionKey"/> and replaces any previous key.</summary>
    internal void Open(byte[] dataEncryptionKey)
    {
        ArgumentNullException.ThrowIfNull(dataEncryptionKey);

        lock (gate)
        {
            key?.Dispose();
            key = new SecureBuffer(dataEncryptionKey);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public T UseKey<T>(Func<ReadOnlyMemory<byte>, T> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        lock (gate)
        {
            if (key is null || key.IsDisposed)
            {
                throw new VaultLockedException();
            }

            return action(key.Memory);
        }
    }

    public void Lock()
    {
        bool changed;

        lock (gate)
        {
            changed = key is not null;
            key?.Dispose();
            key = null;
        }

        if (changed)
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose() => Lock();
}
