using System.Security.Cryptography;
using System.Text;
using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Issues and redeems one-time recovery codes.
///
/// Each code gets its own salt and seals an independent copy of the vault key with
/// AES-256-GCM under a key derived from the code alone. No Windows profile is
/// involved, so a code still works after a password reset, a Hello re-enrolment or
/// a move to another machine. That also means a code is as powerful as the vault
/// itself and has to be stored offline.
/// </summary>
public sealed class RecoveryCodeService(
    IRecoveryCodeRepository repository,
    IKeyDerivationService keyDerivation,
    IPayloadProtector payloadProtector,
    IVaultSession session,
    IClock clock) : IRecoveryCodeService
{
    /// <summary>Crockford style alphabet: no I, L, O or U, so codes cannot be misread.</summary>
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789";

    private const int GroupsPerCode = 3;
    private const int CharactersPerGroup = 5;
    private const char GroupSeparator = '-';

    // Renamed to Keyward in 1.4.0, but this literal must NOT follow. It is a
    // cryptographic domain separator sealed into every vault written by 1.3.x and
    // earlier; changing it makes that data permanently undecryptable.
    private static ReadOnlySpan<byte> RecoveryAssociatedData => "keylocker.recovery.v1"u8;

    private readonly IRecoveryCodeRepository repository = repository;
    private readonly IKeyDerivationService keyDerivation = keyDerivation;
    private readonly IPayloadProtector payloadProtector = payloadProtector;
    private readonly IVaultSession session = session;
    private readonly IClock clock = clock;

    public async Task<RecoveryCodeSet> RegenerateAsync(CancellationToken cancellationToken = default)
    {
        byte[] dataKey = session.UseKey(key => key.ToArray());

        try
        {
            return await IssueAsync(dataKey, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    /// <summary>Issues codes for a key that is not in the session yet, during vault creation.</summary>
    internal async Task<RecoveryCodeSet> IssueAsync(
        byte[] dataKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataKey);

        var codes = new List<string>(RecoveryCodeSet.CodeCount);
        var seeds = new List<RecoveryCodeSeed>(RecoveryCodeSet.CodeCount);

        for (int i = 0; i < RecoveryCodeSet.CodeCount; i++)
        {
            string code = GenerateCode();
            byte[] salt = SecureRandom.GetBytes(CryptoConstants.SaltSizeBytes);
            byte[] wrappingKey = DeriveWrappingKey(code, salt);

            try
            {
                seeds.Add(new RecoveryCodeSeed(
                    salt,
                    payloadProtector.Encrypt(wrappingKey, dataKey, RecoveryAssociatedData)));
                codes.Add(code);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrappingKey);
            }
        }

        DateTimeOffset now = clock.UtcNow;
        await repository.ReplaceAllAsync(seeds, now, cancellationToken).ConfigureAwait(false);

        return new RecoveryCodeSet(codes, now);
    }

    public Task<int> CountRemainingAsync(CancellationToken cancellationToken = default) =>
        repository.CountUnusedAsync(cancellationToken);

    public async Task<byte[]?> RedeemAsync(
        ReadOnlyMemory<char> code,
        CancellationToken cancellationToken = default)
    {
        string normalized = Normalize(code.Span);

        if (normalized.Length == 0)
        {
            return null;
        }

        IReadOnlyList<RecoveryCodeRecord> records = await repository.GetUnusedAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (RecoveryCodeRecord record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();

            byte[] wrappingKey = DeriveWrappingKey(normalized, record.Salt);

            try
            {
                byte[] dataKey = payloadProtector.Decrypt(
                    wrappingKey,
                    record.SealedKey,
                    RecoveryAssociatedData);

                await repository.MarkUsedAsync(record.Id, clock.UtcNow, cancellationToken)
                    .ConfigureAwait(false);

                return dataKey;
            }
            catch (VaultIntegrityException)
            {
                // This code is not the one; keep trying the remaining rows.
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrappingKey);
            }
        }

        return null;
    }

    private byte[] DeriveWrappingKey(string code, byte[] salt) => keyDerivation.Derive(
        code.AsSpan(),
        salt,
        CryptoConstants.BackupKdfIterations,
        CryptoConstants.KeySizeBytes);

    private static string GenerateCode()
    {
        var builder = new StringBuilder(GroupsPerCode * (CharactersPerGroup + 1));

        for (int group = 0; group < GroupsPerCode; group++)
        {
            if (group > 0)
            {
                builder.Append(GroupSeparator);
            }

            for (int i = 0; i < CharactersPerGroup; i++)
            {
                builder.Append(CodeAlphabet[SecureRandom.GetInt32(CodeAlphabet.Length)]);
            }
        }

        return builder.ToString();
    }

    /// <summary>Accepts the code however the user typed it: spaces, dashes and lower case.</summary>
    private static string Normalize(ReadOnlySpan<char> code)
    {
        var builder = new StringBuilder(code.Length);

        foreach (char character in code)
        {
            char upper = char.ToUpperInvariant(character);

            if (CodeAlphabet.Contains(upper, StringComparison.Ordinal))
            {
                builder.Append(upper);
            }
        }

        if (builder.Length != GroupsPerCode * CharactersPerGroup)
        {
            return string.Empty;
        }

        for (int group = GroupsPerCode - 1; group > 0; group--)
        {
            builder.Insert(group * CharactersPerGroup, GroupSeparator);
        }

        return builder.ToString();
    }
}
