using System.Security.Cryptography;
using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Owns the vault lifecycle.
///
/// Key hierarchy:
///   credential (Windows password, Hello signature or application PIN)
///     --PBKDF2-SHA512--> entropy
///     --DPAPI, current user--> wraps a random 256-bit data encryption key
///     --AES-256-GCM--> every stored payload
///
/// Consequences: the file is unreadable without both the Windows profile and the
/// enrolled credential, and rotating that credential only re-wraps the key, never
/// re-encrypts the data. Recovery codes seal a parallel copy of the same key without
/// DPAPI, so the vault survives a lost profile or a reset Hello credential.
/// </summary>
public sealed class VaultService : IVaultService
{
    // Renamed to Keyward in 1.4.0, but this literal must NOT follow. It is a
    // cryptographic domain separator sealed into every vault written by 1.3.x and
    // earlier; changing it makes that data permanently undecryptable.
    private static ReadOnlySpan<byte> KeyCheckAssociatedData => "keylocker.metadata.keycheck"u8;

    private readonly IVaultMetadataRepository metadataRepository;
    private readonly IDatabaseInitializer databaseInitializer;
    private readonly ISqliteConnectionFactory connectionFactory;
    private readonly IWindowsCredentialValidator credentialValidator;
    private readonly IAuthMethodProbe methodProbe;
    private readonly Dictionary<VaultAuthMode, IAuthenticationStrategy> strategies;
    private readonly IKeyDerivationService keyDerivation;
    private readonly IKeyProtector keyProtector;
    private readonly IPayloadProtector payloadProtector;
    private readonly RecoveryCodeService recoveryCodeService;
    private readonly VaultSession session;
    private readonly IClock clock;

    public VaultService(
        IVaultMetadataRepository metadataRepository,
        IDatabaseInitializer databaseInitializer,
        ISqliteConnectionFactory connectionFactory,
        IWindowsCredentialValidator credentialValidator,
        IAuthMethodProbe methodProbe,
        IEnumerable<IAuthenticationStrategy> authenticationStrategies,
        IKeyDerivationService keyDerivation,
        IKeyProtector keyProtector,
        IPayloadProtector payloadProtector,
        RecoveryCodeService recoveryCodeService,
        VaultSession session,
        IClock clock)
    {
        this.metadataRepository = metadataRepository;
        this.databaseInitializer = databaseInitializer;
        this.connectionFactory = connectionFactory;
        this.credentialValidator = credentialValidator;
        this.methodProbe = methodProbe;
        this.keyDerivation = keyDerivation;
        this.keyProtector = keyProtector;
        this.payloadProtector = payloadProtector;
        this.recoveryCodeService = recoveryCodeService;
        this.session = session;
        this.clock = clock;

        strategies = authenticationStrategies.ToDictionary(strategy => strategy.Mode);
    }

    public bool VaultExists => connectionFactory.DatabaseExists;

    public Task<AuthMethodAvailability> DetectMethodsAsync(CancellationToken cancellationToken = default) =>
        methodProbe.DetectAsync(cancellationToken);

    public async Task<VaultAuthMode?> GetConfiguredModeAsync(CancellationToken cancellationToken = default)
    {
        if (!VaultExists)
        {
            return null;
        }

        await databaseInitializer.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
        VaultMetadata? metadata = await metadataRepository.GetAsync(cancellationToken).ConfigureAwait(false);
        return metadata?.AuthMode;
    }

    public async Task<VaultInitializationResult> InitializeAsync(
        VaultCredential credential,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credential);

        await databaseInitializer.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);

        if (await metadataRepository.ExistsAsync(cancellationToken).ConfigureAwait(false))
        {
            UnlockResult existing = await UnlockAsync(credential, cancellationToken).ConfigureAwait(false);
            return new VaultInitializationResult(existing, RecoveryCodeSet.Empty);
        }

        byte[] salt = SecureRandom.GetBytes(CryptoConstants.SaltSizeBytes);

        AuthenticationOutcome outcome = await AuthenticateAsync(
            credential,
            salt,
            isEnrollment: true,
            cancellationToken).ConfigureAwait(false);

        if (!outcome.IsSuccess)
        {
            return new VaultInitializationResult(ToUnlockResult(outcome, credential.Mode), RecoveryCodeSet.Empty);
        }

        byte[] dataKey = SecureRandom.GetBytes(CryptoConstants.KeySizeBytes);
        byte[] entropy = DeriveEntropy(outcome.KeyPhrase.Span, salt, keyDerivation.DefaultIterations);

        try
        {
            DateTimeOffset now = clock.UtcNow;
            var metadata = new VaultMetadata
            {
                KeySalt = salt,
                WrappedKey = keyProtector.Protect(dataKey, entropy),
                KeyCheck = payloadProtector.Encrypt(dataKey, CryptoConstants.KeyCheckPlaintext, KeyCheckAssociatedData),
                KdfIterations = keyDerivation.DefaultIterations,
                OwnerSid = credentialValidator.CurrentUserSid,
                AuthMode = credential.Mode,
                CreatedAt = now,
                UpdatedAt = now,
            };

            await metadataRepository.InsertAsync(metadata, cancellationToken).ConfigureAwait(false);

            RecoveryCodeSet codes = await recoveryCodeService.IssueAsync(dataKey, cancellationToken)
                .ConfigureAwait(false);

            session.Open(dataKey);
            dataKey = [];

            return new VaultInitializationResult(UnlockResult.Success, codes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(entropy);
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    public async Task<UnlockResult> UnlockAsync(
        VaultCredential credential,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credential);

        await databaseInitializer.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);

        VaultMetadata? metadata = await metadataRepository.GetAsync(cancellationToken).ConfigureAwait(false);
        if (metadata is null)
        {
            VaultInitializationResult created = await InitializeAsync(credential, cancellationToken)
                .ConfigureAwait(false);
            return created.Result;
        }

        if (!string.Equals(metadata.OwnerSid, credentialValidator.CurrentUserSid, StringComparison.Ordinal))
        {
            return new UnlockResult(UnlockStatus.ForeignVault);
        }

        AuthenticationOutcome outcome = await AuthenticateAsync(
            credential,
            metadata.KeySalt,
            isEnrollment: false,
            cancellationToken).ConfigureAwait(false);

        if (!outcome.IsSuccess)
        {
            return ToUnlockResult(outcome, credential.Mode);
        }

        byte[]? dataKey = TryOpenKey(metadata, outcome.KeyPhrase.Span);
        if (dataKey is null)
        {
            // The credential itself is valid, so the stored blob was sealed with an older secret.
            return new UnlockResult(UnlockStatus.PasswordRotationRequired);
        }

        try
        {
            if (!VerifyKeyCheck(metadata, dataKey))
            {
                return new UnlockResult(UnlockStatus.VaultCorrupted);
            }

            session.Open(dataKey);
            dataKey = null;
            return UnlockResult.Success;
        }
        finally
        {
            if (dataKey is not null)
            {
                CryptographicOperations.ZeroMemory(dataKey);
            }
        }
    }

    public async Task<UnlockResult> RotateProtectionAsync(
        VaultCredential previous,
        VaultCredential current,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);

        VaultMetadata? metadata = await metadataRepository.GetAsync(cancellationToken).ConfigureAwait(false);
        if (metadata is null)
        {
            return new UnlockResult(UnlockStatus.VaultCorrupted);
        }

        AuthenticationOutcome previousOutcome = await AuthenticateAsync(
            previous,
            metadata.KeySalt,
            isEnrollment: false,
            cancellationToken).ConfigureAwait(false);

        byte[]? dataKey = previousOutcome.IsSuccess
            ? TryOpenKey(metadata, previousOutcome.KeyPhrase.Span)
            : null;

        if (dataKey is null)
        {
            return new UnlockResult(UnlockStatus.InvalidCredentials);
        }

        try
        {
            if (!VerifyKeyCheck(metadata, dataKey))
            {
                return new UnlockResult(UnlockStatus.VaultCorrupted);
            }

            return await ResealAsync(metadata, current, dataKey, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    public async Task<UnlockResult> RecoverAsync(
        ReadOnlyMemory<char> recoveryCode,
        VaultCredential newCredential,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(newCredential);

        await databaseInitializer.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);

        VaultMetadata? metadata = await metadataRepository.GetAsync(cancellationToken).ConfigureAwait(false);
        if (metadata is null)
        {
            return new UnlockResult(UnlockStatus.VaultCorrupted);
        }

        byte[]? dataKey = await recoveryCodeService.RedeemAsync(recoveryCode, cancellationToken)
            .ConfigureAwait(false);

        if (dataKey is null)
        {
            return new UnlockResult(UnlockStatus.InvalidRecoveryCode);
        }

        try
        {
            if (!VerifyKeyCheck(metadata, dataKey))
            {
                return new UnlockResult(UnlockStatus.VaultCorrupted);
            }

            return await ResealAsync(metadata, newCredential, dataKey, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    public Task<RecoveryCodeSet> RegenerateRecoveryCodesAsync(CancellationToken cancellationToken = default) =>
        recoveryCodeService.RegenerateAsync(cancellationToken);

    public Task<int> CountRemainingRecoveryCodesAsync(CancellationToken cancellationToken = default) =>
        recoveryCodeService.CountRemainingAsync(cancellationToken);

    public void Lock() => session.Lock();

    /// <summary>Re-wraps <paramref name="dataKey"/> under <paramref name="credential"/> and opens the session.</summary>
    private async Task<UnlockResult> ResealAsync(
        VaultMetadata metadata,
        VaultCredential credential,
        byte[] dataKey,
        CancellationToken cancellationToken)
    {
        AuthenticationOutcome outcome = await AuthenticateAsync(
            credential,
            metadata.KeySalt,
            isEnrollment: true,
            cancellationToken).ConfigureAwait(false);

        if (!outcome.IsSuccess)
        {
            return ToUnlockResult(outcome, credential.Mode);
        }

        byte[] entropy = DeriveEntropy(outcome.KeyPhrase.Span, metadata.KeySalt, keyDerivation.DefaultIterations);

        try
        {
            metadata.WrappedKey = keyProtector.Protect(dataKey, entropy);
            metadata.KdfIterations = keyDerivation.DefaultIterations;
            metadata.AuthMode = credential.Mode;
            metadata.UpdatedAt = clock.UtcNow;

            await metadataRepository.UpdateAsync(metadata, cancellationToken).ConfigureAwait(false);

            session.Open((byte[])dataKey.Clone());
            return UnlockResult.Success;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(entropy);
        }
    }

    private Task<AuthenticationOutcome> AuthenticateAsync(
        VaultCredential credential,
        ReadOnlyMemory<byte> salt,
        bool isEnrollment,
        CancellationToken cancellationToken)
    {
        if (!strategies.TryGetValue(credential.Mode, out IAuthenticationStrategy? strategy))
        {
            return Task.FromResult(AuthenticationOutcome.Failure(AuthenticationStatus.Unavailable));
        }

        return strategy.AuthenticateAsync(credential.Secret, salt, isEnrollment, cancellationToken);
    }

    private static UnlockResult ToUnlockResult(AuthenticationOutcome outcome, VaultAuthMode mode) =>
        outcome.Status switch
        {
            AuthenticationStatus.InvalidSecret when mode == VaultAuthMode.ApplicationPin =>
                new UnlockResult(UnlockStatus.PinRejected),
            AuthenticationStatus.InvalidSecret => new UnlockResult(UnlockStatus.InvalidCredentials),
            AuthenticationStatus.Cancelled => new UnlockResult(UnlockStatus.Cancelled),
            AuthenticationStatus.Unavailable => new UnlockResult(UnlockStatus.MethodUnavailable),
            _ => UnlockResult.Success,
        };

    private byte[] DeriveEntropy(ReadOnlySpan<char> keyPhrase, ReadOnlySpan<byte> salt, int iterations) =>
        keyDerivation.Derive(keyPhrase, salt, iterations, CryptoConstants.KeySizeBytes);

    private byte[]? TryOpenKey(VaultMetadata metadata, ReadOnlySpan<char> keyPhrase)
    {
        byte[] entropy = DeriveEntropy(keyPhrase, metadata.KeySalt, metadata.KdfIterations);

        try
        {
            return keyProtector.TryUnprotect(metadata.WrappedKey, entropy);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(entropy);
        }
    }

    private bool VerifyKeyCheck(VaultMetadata metadata, byte[] dataKey)
    {
        try
        {
            byte[] plaintext = payloadProtector.Decrypt(dataKey, metadata.KeyCheck, KeyCheckAssociatedData);
            return CryptographicOperations.FixedTimeEquals(plaintext, CryptoConstants.KeyCheckPlaintext);
        }
        catch (VaultIntegrityException)
        {
            return false;
        }
    }
}
