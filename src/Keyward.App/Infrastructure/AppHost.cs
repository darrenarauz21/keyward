using Keyward.App.Services;
using Keyward.App.ViewModels;
using Keyward.Core.Abstractions;
using Keyward.Core.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Keyward.App.Infrastructure;

/// <summary>
/// Composition root. Keeping registration in one place makes the dependency
/// graph explicit and keeps <see cref="App"/> free of wiring logic.
/// </summary>
internal static class AppHost
{
    private static ServiceProvider? provider;

    internal static IServiceProvider Services =>
        provider ?? throw new InvalidOperationException("The host has not been initialised.");

    internal static void Initialize()
    {
        if (provider is not null)
        {
            return;
        }

        var services = new ServiceCollection();

        services.AddKeywardCore();

        // Replaces the no-op registered by the core layer.
        services.AddSingleton<IInteractivePromptHost, WindowPromptHost>();

        services.AddSingleton<IUiDispatcher, UiDispatcher>();
        services.AddSingleton<ILocalizationService, ResourceLocalizationService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IAutoLockService, AutoLockService>();

        // The shell integration needs the concrete type to pump window messages.
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<ITrayIconService>(sp => sp.GetRequiredService<TrayIconService>());

        services.AddSingleton<ShellViewModel>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<VaultViewModel>();
        services.AddTransient<GeneratorViewModel>();
        services.AddTransient<HealthViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<TrashViewModel>();
        services.AddTransient<FolderManagerViewModel>();
        services.AddTransient<ShareViewModel>();
        services.AddTransient<LanViewModel>();
        services.AddTransient<EntryEditorViewModel>();

        provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
    }

    internal static T Resolve<T>()
        where T : notnull => Services.GetRequiredService<T>();

    internal static void Shutdown()
    {
        provider?.Dispose();
        provider = null;
    }
}
