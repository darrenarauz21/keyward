namespace Keyward.Core.Services;

/// <summary>
/// RFC 4648 Base32, the alphabet every authenticator uses for TOTP seeds.
///
/// This is not the Crockford variant the API key generator produces: that one drops
/// ambiguous letters to be read aloud, while this one has to match what the service
/// on the other side printed in its QR code.
/// </summary>
internal static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int BitsPerCharacter = 5;
    private const int BitsPerByte = 8;

    /// <summary>
    /// Decodes a seed. Spaces and padding are tolerated because services print the
    /// secret in groups of four and users paste it as shown.
    /// </summary>
    internal static bool TryDecode(string? value, out byte[] result)
    {
        result = [];

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var bytes = new List<byte>(value.Length * BitsPerCharacter / BitsPerByte);
        int buffer = 0;
        int bitsInBuffer = 0;

        foreach (char character in value)
        {
            if (character is ' ' or '-' or '=')
            {
                continue;
            }

            int index = Alphabet.IndexOf(char.ToUpperInvariant(character), StringComparison.Ordinal);

            if (index < 0)
            {
                return false;
            }

            buffer = (buffer << BitsPerCharacter) | index;
            bitsInBuffer += BitsPerCharacter;

            if (bitsInBuffer < BitsPerByte)
            {
                continue;
            }

            bitsInBuffer -= BitsPerByte;
            bytes.Add((byte)((buffer >> bitsInBuffer) & 0xFF));
        }

        if (bytes.Count == 0)
        {
            return false;
        }

        // Leftover bits are the padding of the last group and must all be zero; anything
        // else means the text was truncated rather than merely unpadded.
        if (bitsInBuffer > 0 && (buffer & ((1 << bitsInBuffer) - 1)) != 0)
        {
            return false;
        }

        result = [.. bytes];
        return true;
    }
}
