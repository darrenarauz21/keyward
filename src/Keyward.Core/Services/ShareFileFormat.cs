using System.Buffers.Binary;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// On-disk shape of a .klshare file.
///
/// <code>
/// magic          8    "KWSH0001"
/// senderSign     65   sender's signing key
/// senderAgree    65   sender's agreement key
/// ephemeral      65   this message's one-off key
/// recipient      65   who it was sealed to, so the wrong vault fails loudly
/// length         4    ciphertext length, little endian
/// ciphertext     n    AES-256-GCM, bound to everything above as associated data
/// signature      m    sender's signature over the ciphertext
/// </code>
///
/// The associated data fed to AES-GCM is the magic plus the three long-lived keys:
/// sender signing, sender agreement, recipient agreement. Editing any of them breaks
/// decryption instead of being ignored.
///
/// The ephemeral key and the length are deliberately left out of it, because both are
/// already covered elsewhere and adding them would mean sealing twice to learn the
/// length. The ephemeral key goes into the HKDF info, so swapping it derives a
/// different key; the length only slices bytes the GCM tag then authenticates.
///
/// The recipient key is in the clear on purpose — a file you cannot open should say
/// so immediately rather than after a failed decryption.
/// </summary>
internal static class ShareFileFormat
{
    private static ReadOnlySpan<byte> Magic => "KWSH0001"u8;

    private const int KeySize = 65;
    private const int HeaderSize = 8 + (KeySize * 4) + 4;

    internal static byte[] Write(SealedMessage message, IdentityPublicKeys recipient)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(recipient);

        byte[] header = BuildHeader(
            message.Sender,
            message.EphemeralKey,
            recipient.AgreementKey,
            message.Ciphertext.Length);

        byte[] file = new byte[header.Length + message.Ciphertext.Length + message.Signature.Length];

        header.CopyTo(file, 0);
        message.Ciphertext.CopyTo(file, header.Length);
        message.Signature.CopyTo(file, header.Length + message.Ciphertext.Length);

        return file;
    }

    /// <summary>Parses a file without opening it, so the sender can be shown first.</summary>
    internal static ShareFileContents Read(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Length < HeaderSize || !file.AsSpan(0, 8).SequenceEqual(Magic))
        {
            throw new VaultIntegrityException("The file is not a Keyward share.");
        }

        int offset = 8;
        byte[] senderSign = Slice(file, ref offset, KeySize);
        byte[] senderAgree = Slice(file, ref offset, KeySize);
        byte[] ephemeral = Slice(file, ref offset, KeySize);
        byte[] recipient = Slice(file, ref offset, KeySize);

        int ciphertextLength = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(offset, 4));
        offset += 4;

        // A length field is attacker controlled until the tag is checked, so it is
        // validated against the file itself before being used to slice.
        if (ciphertextLength < 0 || offset + ciphertextLength > file.Length)
        {
            throw new VaultIntegrityException("The share file is truncated.");
        }

        byte[] ciphertext = Slice(file, ref offset, ciphertextLength);
        byte[] signature = file.AsSpan(offset).ToArray();

        if (signature.Length == 0)
        {
            throw new VaultIntegrityException("The share file carries no signature.");
        }

        return new ShareFileContents
        {
            Message = new SealedMessage
            {
                Sender = new IdentityPublicKeys { SigningKey = senderSign, AgreementKey = senderAgree },
                EphemeralKey = ephemeral,
                Ciphertext = ciphertext,
                Signature = signature,
            },
            RecipientAgreementKey = recipient,
            AssociatedData = AssociatedDataFor(
                new IdentityPublicKeys { SigningKey = senderSign, AgreementKey = senderAgree },
                recipient),
        };
    }

    /// <summary>
    /// Binds a message to the three identities it concerns. Rebuilt identically on
    /// both sides, so it never has to be stored separately from the file.
    /// </summary>
    internal static byte[] AssociatedDataFor(
        IdentityPublicKeys sender,
        ReadOnlySpan<byte> recipientAgreementKey)
    {
        ArgumentNullException.ThrowIfNull(sender);

        byte[] associatedData = new byte[8 + (KeySize * 3)];

        Magic.CopyTo(associatedData);
        sender.SigningKey.CopyTo(associatedData, 8);
        sender.AgreementKey.CopyTo(associatedData, 8 + KeySize);
        recipientAgreementKey.CopyTo(associatedData.AsSpan(8 + (KeySize * 2)));

        return associatedData;
    }

    private static byte[] BuildHeader(
        IdentityPublicKeys sender,
        ReadOnlySpan<byte> ephemeral,
        ReadOnlySpan<byte> recipientAgreementKey,
        int ciphertextLength)
    {
        byte[] header = new byte[HeaderSize];

        Magic.CopyTo(header);
        sender.SigningKey.CopyTo(header, 8);
        sender.AgreementKey.CopyTo(header, 8 + KeySize);
        ephemeral.CopyTo(header.AsSpan(8 + (KeySize * 2)));
        recipientAgreementKey.CopyTo(header.AsSpan(8 + (KeySize * 3)));

        BinaryPrimitives.WriteInt32LittleEndian(
            header.AsSpan(8 + (KeySize * 4)),
            ciphertextLength);

        return header;
    }

    private static byte[] Slice(byte[] file, ref int offset, int length)
    {
        byte[] slice = file.AsSpan(offset, length).ToArray();
        offset += length;
        return slice;
    }
}

/// <summary>A parsed but still sealed share file.</summary>
internal sealed class ShareFileContents
{
    public required SealedMessage Message { get; init; }

    /// <summary>Which identity the file was sealed to.</summary>
    public required byte[] RecipientAgreementKey { get; init; }

    public required byte[] AssociatedData { get; init; }
}
