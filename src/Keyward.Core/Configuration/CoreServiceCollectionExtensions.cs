using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Data;
using Keyward.Core.Net;
using Keyward.Core.Security;
using Keyward.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Keyward.Core.Configuration;

/// <summary>Single composition point for the domain layer.</summary>
public static class CoreServiceCollectionExtensions
{
    /// <summary>Registers storage, cryptography, authentication and domain services.</summary>
    /// <param name="services">Target container.</param>
    /// <param name="rootDirectory">Overrides the default data directory. Used by tests.</param>
    public static IServiceCollection AddKeywardCore(
        this IServiceCollection services,
        string? rootDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(_ => rootDirectory is null ? new VaultPaths() : new VaultPaths(rootDirectory));

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ISqliteConnectionFactory, SqliteConnectionFactory>();
        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();

        services.AddSingleton<IKeyDerivationService, Pbkdf2KeyDerivationService>();
        services.AddSingleton<IKeyProtector, DpapiKeyProtector>();
        services.AddSingleton<IPayloadProtector, AesGcmPayloadProtector>();

        // The presentation layer replaces this with one that raises its window.
        services.AddSingleton<IInteractivePromptHost, NullInteractivePromptHost>();

        services.AddSingleton<IWindowsCredentialValidator, WindowsCredentialValidator>();
        services.AddSingleton<IAuthenticationStrategy, WindowsPasswordAuthenticationStrategy>();
        services.AddSingleton<IAuthenticationStrategy, WindowsHelloAuthenticationStrategy>();
        services.AddSingleton<IAuthenticationStrategy, ApplicationPinAuthenticationStrategy>();
        services.AddSingleton<IAuthMethodProbe, AuthMethodProbe>();

        services.AddSingleton<IVaultMetadataRepository, VaultMetadataRepository>();
        services.AddSingleton<ICredentialRepository, CredentialRepository>();
        services.AddSingleton<IFolderRepository, FolderRepository>();
        services.AddSingleton<ISettingsRepository, SettingsRepository>();
        services.AddSingleton<IRecoveryCodeRepository, RecoveryCodeRepository>();
        services.AddSingleton<IIdentityRepository, IdentityRepository>();
        services.AddSingleton<IContactRepository, ContactRepository>();
        services.AddSingleton<IShareEventRepository, ShareEventRepository>();

        services.AddSingleton<VaultSession>();
        services.AddSingleton<IVaultSession>(sp => sp.GetRequiredService<VaultSession>());

        services.AddSingleton<RecoveryCodeService>();
        services.AddSingleton<IRecoveryCodeService>(sp => sp.GetRequiredService<RecoveryCodeService>());
        services.AddSingleton<IVaultService, VaultService>();

        services.AddSingleton<ICredentialService, CredentialService>();
        services.AddSingleton<IFolderService, FolderService>();
        services.AddSingleton<IPasswordGenerator, PasswordGenerator>();
        services.AddSingleton<IApiKeyGenerator, ApiKeyGenerator>();
        services.AddSingleton<ITotpGenerator, TotpGenerator>();
        services.AddSingleton<IPasswordStrengthEvaluator, PasswordStrengthEvaluator>();
        services.AddSingleton<IAppSettingsService, AppSettingsService>();
        services.AddSingleton<IVaultHealthService, VaultHealthService>();
        services.AddSingleton<IVaultBackupService, VaultBackupService>();

        // Sharing. ShareService needs the concrete identity service: sealing borrows
        // the raw seed for the length of one call, which is not part of the public
        // contract and must not be.
        services.AddSingleton<IdentityService>();
        services.AddSingleton<IIdentityService>(sp => sp.GetRequiredService<IdentityService>());
        services.AddSingleton<IContactService, ContactService>();
        services.AddSingleton<ShareService>();
        services.AddSingleton<IShareService>(sp => sp.GetRequiredService<ShareService>());

        // Local network sharing. Both hold sockets, so both are singletons and both
        // are started and stopped by the view that uses them.
        services.AddSingleton<LanDiscoveryService>();
        services.AddSingleton<LanPeerService>();

        return services;
    }
}
