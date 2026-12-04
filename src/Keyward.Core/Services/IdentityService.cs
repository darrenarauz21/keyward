using System.Security.Cryptography;
using System.Text.Json;
using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// This vault's sharing identity. The seed is sealed under the vault key, so the
/// identity is exactly as protected as the passwords it is used to share.
/// </summary>
public sealed class IdentityService : IIdentityService
{
    private const string Scope = "identity";

    /// <summary>
    /// There is only ever one identity row, so the associated data has no real id to
    /// bind to. A fixed value still binds the seed to this scope, which stops a blob
    /// from another table being dropped in its place.
    /// </summary>
    private static readonly Guid IdentityScopeId = new("9f2b1c4e-0000-4000-8000-000000000001");

    private readonly IIdentityRepository repository;
    private readonly IContactRepository contacts;
    private readonly PayloadSerializer serializer;
    private readonly IClock clock;

    public IdentityService(
        IIdentityRepository repository,
        IContactRepository contacts,
        IPayloadProtector protector,
        IVaultSession session,
        IClock clock)
    {
        this.repository = repository;
        this.contacts = contacts;
        this.clock = clock;
        serializer = new PayloadSerializer(protector, session);
    }

    public async Task<bool> ExistsAsync(CancellationToken cancellationToken = default) =>
        await repository.GetAsync(cancellationToken).ConfigureAwait(false) is not null;

    public async Task<VaultIdentity> GetOrCreateAsync(CancellationToken cancellationToken = default)
    {
        IdentityRecord? record = await repository.GetAsync(cancellationToken).ConfigureAwait(false);

        return record is null
            ? await CreateAsync(cancellationToken).ConfigureAwait(false)
            : ToIdentity(record);
    }

    public async Task<VaultIdentity> RotateAsync(CancellationToken cancellationToken = default)
    {
        VaultIdentity identity = await CreateAsync(cancellationToken).ConfigureAwait(false);

        // Every contact now sees different digits, so none of them are verified any
        // more. Saying so loudly is the point: a rotation nobody notices is exactly
        // what an attacker substituting their own keys would want.
        await contacts.ClearVerificationAsync(cancellationToken).ConfigureAwait(false);

        return identity;
    }

    public async Task<string> GetPairFingerprintAsync(
        Contact contact,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);

        VaultIdentity self = await GetOrCreateAsync(cancellationToken).ConfigureAwait(false);
        return ShareCryptography.PairFingerprint(self.PublicKeys, contact.PublicKeys);
    }

    public async Task<string> GetOwnFingerprintAsync(CancellationToken cancellationToken = default)
    {
        VaultIdentity self = await GetOrCreateAsync(cancellationToken).ConfigureAwait(false);
        return ShareCryptography.Fingerprint(self.PublicKeys);
    }

    public async Task ExportCardAsync(
        string destinationPath,
        string label,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        VaultIdentity identity = await GetOrCreateAsync(cancellationToken).ConfigureAwait(false);

        var document = new IdentityCardDocument
        {
            Label = label?.Trim() ?? string.Empty,
            SigningKey = identity.PublicKeys.SigningKey,
            AgreementKey = identity.PublicKeys.AgreementKey,
        };

        byte[] card = JsonSerializer.SerializeToUtf8Bytes(
            document,
            VaultJsonContext.Default.IdentityCardDocument);

        await File.WriteAllBytesAsync(destinationPath, card, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IdentityCard> ReadCardAsync(
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        byte[] bytes = await File.ReadAllBytesAsync(sourcePath, cancellationToken).ConfigureAwait(false);

        IdentityCardDocument? document;

        try
        {
            document = JsonSerializer.Deserialize(bytes, VaultJsonContext.Default.IdentityCardDocument);
        }
        catch (JsonException ex)
        {
            throw new VaultIntegrityException("The file is not a Keyward identity card.", ex);
        }

        if (document is null
            || document.SigningKey.Length != IdentityKeys.PublicKeySizeBytes
            || document.AgreementKey.Length != IdentityKeys.PublicKeySizeBytes)
        {
            throw new VaultIntegrityException("The file is not a Keyward identity card.");
        }

        var publicKeys = new IdentityPublicKeys
        {
            SigningKey = document.SigningKey,
            AgreementKey = document.AgreementKey,
        };

        // Rejected here rather than at first use: a card with a point that is not on
        // the curve should fail while it is still just a file.
        EnsureUsable(publicKeys);

        VaultIdentity self = await GetOrCreateAsync(cancellationToken).ConfigureAwait(false);

        return new IdentityCard
        {
            Label = document.Label,
            PublicKeys = publicKeys,
            Fingerprint = ShareCryptography.PairFingerprint(self.PublicKeys, publicKeys),
        };
    }

    private static void EnsureUsable(IdentityPublicKeys publicKeys)
    {
        try
        {
            using var signing = ECDsa.Create(IdentityKeys.ImportPoint(publicKeys.SigningKey));
            using var agreement = ECDiffieHellman.Create(IdentityKeys.ImportPoint(publicKeys.AgreementKey));
        }
        // Windows CNG reports a point that is not on the curve as
        // PlatformNotSupportedException rather than a cryptographic error, so that one
        // has to be caught too or a malformed card surfaces as "platform not supported".
        catch (Exception ex)
            when (ex is CryptographicException or ArgumentException or PlatformNotSupportedException)
        {
            throw new VaultIntegrityException("The identity card carries an unusable key.", ex);
        }
    }

    /// <summary>
    /// Hands the raw seed to <paramref name="action"/> for the length of one operation.
    ///
    /// Creates the identity if there is none: sealing a file is a first use like any
    /// other, and failing here would mean the first person to click share is told the
    /// vault has no identity instead of simply getting one.
    /// </summary>
    internal async Task<T> UseSeedAsync<T>(
        Func<byte[], T> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (await repository.GetAsync(cancellationToken).ConfigureAwait(false) is null)
        {
            await CreateAsync(cancellationToken).ConfigureAwait(false);
        }

        IdentityRecord record = await repository.GetAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The sharing identity could not be created.");

        byte[] seed = Unseal(record);

        try
        {
            return action(seed);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
        }
    }

    private async Task<VaultIdentity> CreateAsync(CancellationToken cancellationToken)
    {
        byte[] seed = SecureRandom.GetBytes(IdentityKeys.SeedSizeBytes);

        try
        {
            var record = new IdentityRecord(Seal(seed), clock.UtcNow);
            await repository.SaveAsync(record, cancellationToken).ConfigureAwait(false);

            return new VaultIdentity
            {
                PublicKeys = IdentityKeys.DerivePublicKeys(seed),
                CreatedAt = record.CreatedAt,
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
        }
    }

    private VaultIdentity ToIdentity(IdentityRecord record)
    {
        byte[] seed = Unseal(record);

        try
        {
            return new VaultIdentity
            {
                PublicKeys = IdentityKeys.DerivePublicKeys(seed),
                CreatedAt = record.CreatedAt,
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
        }
    }

    private byte[] Seal(byte[] seed) => serializer.SealBytes(
        seed,
        PayloadSerializer.AssociatedDataFor(Scope, IdentityScopeId));

    private byte[] Unseal(IdentityRecord record) => serializer.OpenBytes(
        record.Seed,
        PayloadSerializer.AssociatedDataFor(Scope, IdentityScopeId));
}
