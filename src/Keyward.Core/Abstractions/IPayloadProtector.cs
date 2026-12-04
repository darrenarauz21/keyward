namespace Keyward.Core.Abstractions;

/// <summary>Authenticated encryption for record payloads.</summary>
public interface IPayloadProtector
{
    /// <summary>Encrypts <paramref name="plaintext"/> binding it to <paramref name="associatedData"/>.</summary>
    byte[] Encrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData);

    /// <summary>Decrypts and verifies. Throws when the payload was tampered with.</summary>
    byte[] Decrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> payload, ReadOnlySpan<byte> associatedData);
}
