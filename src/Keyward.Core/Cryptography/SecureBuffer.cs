using System.Security.Cryptography;

namespace Keyward.Core.Cryptography;

/// <summary>
/// Owns a byte array containing secret material and zeroes it on disposal.
/// Managed memory offers no guarantee against paging, so the vault also relies
/// on short unlock windows and automatic locking.
/// </summary>
public sealed class SecureBuffer : IDisposable
{
    private byte[]? buffer;

    public SecureBuffer(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        buffer = value;
    }

    public int Length => buffer?.Length ?? 0;

    public bool IsDisposed => buffer is null;

    public ReadOnlyMemory<byte> Memory =>
        buffer ?? throw new ObjectDisposedException(nameof(SecureBuffer));

    public ReadOnlySpan<byte> Span =>
        buffer ?? throw new ObjectDisposedException(nameof(SecureBuffer));

    public void Dispose()
    {
        if (buffer is null)
        {
            return;
        }

        CryptographicOperations.ZeroMemory(buffer);
        buffer = null;
    }
}
