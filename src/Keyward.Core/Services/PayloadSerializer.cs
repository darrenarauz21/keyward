using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Keyward.Core.Abstractions;

namespace Keyward.Core.Services;

/// <summary>
/// Bridges domain objects and sealed payloads. Plaintext JSON buffers are zeroed
/// as soon as they have been encrypted or deserialized.
/// </summary>
internal sealed class PayloadSerializer(IPayloadProtector protector, IVaultSession session)
{
    private readonly IPayloadProtector protector = protector;
    private readonly IVaultSession session = session;

    internal byte[] Seal<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, ReadOnlySpan<byte> associatedData)
    {
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(value, typeInfo);
        byte[] associatedDataCopy = associatedData.ToArray();

        try
        {
            return session.UseKey(key => protector.Encrypt(key.Span, plaintext, associatedDataCopy));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    internal T Open<T>(byte[] payload, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, ReadOnlySpan<byte> associatedData)
        where T : class, new()
    {
        byte[] associatedDataCopy = associatedData.ToArray();
        byte[] plaintext = session.UseKey(key => protector.Decrypt(key.Span, payload, associatedDataCopy));

        try
        {
            return JsonSerializer.Deserialize(plaintext, typeInfo) ?? new T();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>
    /// Seals raw bytes. The identity seed is key material, not a document, so it never
    /// becomes JSON on the way in or out.
    /// </summary>
    internal byte[] SealBytes(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData)
    {
        byte[] plaintextCopy = plaintext.ToArray();
        byte[] associatedDataCopy = associatedData.ToArray();

        try
        {
            return session.UseKey(key => protector.Encrypt(key.Span, plaintextCopy, associatedDataCopy));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintextCopy);
        }
    }

    /// <summary>Opens bytes sealed by <see cref="SealBytes"/>. The caller owns the result.</summary>
    internal byte[] OpenBytes(byte[] payload, ReadOnlySpan<byte> associatedData)
    {
        byte[] associatedDataCopy = associatedData.ToArray();
        return session.UseKey(key => protector.Decrypt(key.Span, payload, associatedDataCopy));
    }

    /// <summary>Associated data binds a payload to its row so blobs cannot be swapped.</summary>
    // The "keylocker" prefix is frozen: it is sealed into every credential blob as
    // AES-GCM associated data. Renaming it makes every stored secret undecryptable.
    internal static byte[] AssociatedDataFor(string scope, Guid id) =>
        Encoding.UTF8.GetBytes($"keylocker.{scope}.{id:D}");
}
