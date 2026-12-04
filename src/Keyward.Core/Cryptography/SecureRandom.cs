using System.Security.Cryptography;

namespace Keyward.Core.Cryptography;

/// <summary>Thin wrapper over the platform CSPRNG. No other random source is used for secrets.</summary>
public static class SecureRandom
{
    public static byte[] GetBytes(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        return RandomNumberGenerator.GetBytes(count);
    }

    /// <summary>Uniform integer in <c>[0, exclusiveUpperBound)</c> without modulo bias.</summary>
    public static int GetInt32(int exclusiveUpperBound) =>
        RandomNumberGenerator.GetInt32(exclusiveUpperBound);

    /// <summary>Fisher-Yates shuffle driven by the CSPRNG.</summary>
    public static void Shuffle<T>(IList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = GetInt32(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
