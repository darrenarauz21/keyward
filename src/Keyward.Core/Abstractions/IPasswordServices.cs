using Keyward.Core.Models;

namespace Keyward.Core.Abstractions;

public interface IPasswordGenerator
{
    /// <summary>Generates a password using a cryptographically secure random source.</summary>
    string Generate(PasswordGeneratorOptions options);

    /// <summary>Generates a passphrase of <paramref name="wordCount"/> words joined by <paramref name="separator"/>.</summary>
    string GeneratePassphrase(int wordCount, char separator, bool capitalize, bool includeNumber);
}

/// <summary>Generates machine credentials: API keys, tokens and client secrets.</summary>
public interface IApiKeyGenerator
{
    /// <summary>Generates a key using a cryptographically secure random source.</summary>
    string Generate(ApiKeyGeneratorOptions options);
}

/// <summary>
/// Time-based one-time passwords, RFC 6238. Optional per entry: an entry without a
/// seed simply has no second factor, and nothing in the vault requires one.
/// </summary>
public interface ITotpGenerator
{
    /// <summary>The code valid at <paramref name="timestamp"/>.</summary>
    string Generate(TotpConfiguration configuration, DateTimeOffset timestamp);

    /// <summary>Seconds left before the current code is replaced.</summary>
    int SecondsRemaining(TotpConfiguration configuration, DateTimeOffset timestamp);
}

public interface IPasswordStrengthEvaluator
{
    PasswordStrengthResult Evaluate(string? password);
}

public interface IVaultHealthService
{
    Task<VaultHealthReport> AnalyzeAsync(CancellationToken cancellationToken = default);
}
