using System.Buffers.Binary;
using System.Text.Json;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;
using Keyward.Core.Services;

namespace Keyward.Core.Net;

/// <summary>What one side is sending the other.</summary>
internal enum LanMessageKind
{
    /// <summary>Opening message of a pairing: identity plus a fresh ephemeral key.</summary>
    PairingHello = 1,

    /// <summary>The answer to a hello, carrying the other identity and ephemeral key.</summary>
    PairingAck = 2,

    /// <summary>Sent once a side's user has confirmed the digits on screen.</summary>
    PairingConfirmed = 3,

    /// <summary>Sent when a side gives up, so the other stops waiting.</summary>
    PairingRejected = 4,

    /// <summary>A sealed bundle of entries, identical in format to a .klshare body.</summary>
    Transfer = 5,

    /// <summary>Tells a peer the pairing is off, so it can drop it without waiting to fail.</summary>
    Revoked = 6,
}

/// <summary>
/// Length-prefixed framing over TCP.
///
/// Every frame is [kind:1][length:4 LE][body]. The length is checked against a cap
/// before anything is allocated: the peer is on the same network but not otherwise
/// trusted, and a four byte length field is the classic way to be talked into
/// allocating a gigabyte.
/// </summary>
internal static class LanFraming
{
    internal const int HeaderSize = 5;

    /// <summary>Comfortably above a large bundle of entries, far below anything alarming.</summary>
    internal const int MaximumBodySize = 8 * 1024 * 1024;

    internal static byte[] Write(LanMessageKind kind, ReadOnlySpan<byte> body)
    {
        if (body.Length > MaximumBodySize)
        {
            throw new ArgumentException("The message is too large to send.", nameof(body));
        }

        byte[] frame = new byte[HeaderSize + body.Length];
        frame[0] = (byte)kind;
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(1), body.Length);
        body.CopyTo(frame.AsSpan(HeaderSize));

        return frame;
    }

    /// <summary>Validates a header and returns the body length it promises.</summary>
    internal static int ReadHeader(ReadOnlySpan<byte> header, out LanMessageKind kind)
    {
        if (header.Length < HeaderSize)
        {
            throw new VaultIntegrityException("The message header is truncated.");
        }

        kind = (LanMessageKind)header[0];

        if (!Enum.IsDefined(kind))
        {
            throw new VaultIntegrityException($"Unknown message kind {header[0]}.");
        }

        int length = BinaryPrimitives.ReadInt32LittleEndian(header[1..]);

        if (length < 0 || length > MaximumBodySize)
        {
            throw new VaultIntegrityException("The message length is out of range.");
        }

        return length;
    }
}

/// <summary>Identity and ephemeral key one side offers when pairing.</summary>
internal sealed class PairingGreeting
{
    internal required string DeviceName { get; init; }

    internal required IdentityPublicKeys Identity { get; init; }

    /// <summary>Fresh for every pairing attempt, so a replayed transcript is useless.</summary>
    internal required byte[] Ephemeral { get; init; }

    internal byte[] Serialize() => JsonSerializer.SerializeToUtf8Bytes(
        new PairingGreetingDocument
        {
            DeviceName = DeviceName,
            SigningKey = Identity.SigningKey,
            AgreementKey = Identity.AgreementKey,
            Ephemeral = Ephemeral,
        },
        VaultJsonContext.Default.PairingGreetingDocument);

    internal static PairingGreeting Deserialize(ReadOnlySpan<byte> body)
    {
        PairingGreetingDocument? document;

        try
        {
            document = JsonSerializer.Deserialize(body, VaultJsonContext.Default.PairingGreetingDocument);
        }
        catch (JsonException ex)
        {
            throw new VaultIntegrityException("The pairing greeting could not be read.", ex);
        }

        if (document is null
            || document.SigningKey.Length != IdentityKeys.PublicKeySizeBytes
            || document.AgreementKey.Length != IdentityKeys.PublicKeySizeBytes
            || document.Ephemeral.Length != IdentityKeys.PublicKeySizeBytes)
        {
            throw new VaultIntegrityException("The pairing greeting is malformed.");
        }

        return new PairingGreeting
        {
            DeviceName = document.DeviceName.Length > 64
                ? document.DeviceName[..64]
                : document.DeviceName,
            Identity = new IdentityPublicKeys
            {
                SigningKey = document.SigningKey,
                AgreementKey = document.AgreementKey,
            },
            Ephemeral = document.Ephemeral,
        };
    }
}
