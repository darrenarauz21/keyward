namespace Keyward.Core.Abstractions;

/// <summary>
/// Seals and opens the data encryption key. The implementation binds the sealed
/// blob to the current Windows account so the file is useless on another machine
/// or under another user.
/// </summary>
public interface IKeyProtector
{
    byte[] Protect(ReadOnlySpan<byte> plaintextKey, ReadOnlySpan<byte> entropy);

    /// <summary>Returns <c>null</c> when the blob cannot be opened with the supplied entropy.</summary>
    byte[]? TryUnprotect(byte[] protectedKey, ReadOnlySpan<byte> entropy);
}
