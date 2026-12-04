namespace Keyward.Core.Abstractions;

/// <summary>Derives deterministic key material from a password and a salt.</summary>
public interface IKeyDerivationService
{
    int DefaultIterations { get; }

    /// <summary>Derives <paramref name="length"/> bytes. The caller owns and must clear the result.</summary>
    byte[] Derive(ReadOnlySpan<char> password, ReadOnlySpan<byte> salt, int iterations, int length);
}
