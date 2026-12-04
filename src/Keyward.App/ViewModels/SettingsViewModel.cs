using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Configuration;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>Preferences, encrypted import and export, and recovery code management.</summary>
public sealed partial class SettingsViewModel : ObservableViewModel
{
    private readonly IAppSettingsService settingsService;
    private readonly IVaultBackupService backupService;
    private readonly IVaultService vaultService;
    private readonly IAutoLockService autoLockService;
    private readonly IThemeService themeService;
    private readonly ILocalizationService localization;
    private readonly VaultPaths paths;

    private bool isLoading;

    public SettingsViewModel(
        IAppSettingsService settingsService,
        IVaultBackupService backupService,
        IVaultService vaultService,
        IAutoLockService autoLockService,
        IThemeService themeService,
        ILocalizationService localization,
        VaultPaths paths)
    {
        this.settingsService = settingsService;
        this.backupService = backupService;
        this.vaultService = vaultService;
        this.autoLockService = autoLockService;
        this.themeService = themeService;
        this.localization = localization;
        this.paths = paths;
    }

    /// <summary>Raised with a freshly issued set of recovery codes so the view can display them.</summary>
    public event EventHandler<RecoveryCodeSet>? RecoveryCodesIssued;

    public IReadOnlyList<string> ThemeOptions { get; } = ["Default", "Light", "Dark"];

    public IReadOnlyList<string> LanguageOptions { get; } = ["", "en-US", "es-ES"];

    public string DatabaseLocation => paths.DatabasePath;

    public string BackupsLocation => paths.BackupsDirectory;

    /// <summary>Product version of the running assembly, as shown in the About card.</summary>
    public string AppVersion { get; } = ResolveAppVersion();

    /// <summary>Developer credit stamped into the assembly by Directory.Build.props.</summary>
    public string Developer { get; } = ResolveDeveloper();

    [ObservableProperty]
    private int autoLockMinutes = 5;

    [ObservableProperty]
    private int clipboardClearSeconds = 20;

    [ObservableProperty]
    private bool lockOnSessionLock = true;

    [ObservableProperty]
    private bool enableAnimations = true;

    [ObservableProperty]
    private int passwordAgeWarningDays = 365;

    [ObservableProperty]
    private string selectedTheme = "Default";

    [ObservableProperty]
    private string selectedLanguage = string.Empty;

    [ObservableProperty]
    private bool requiresRestart;

    [ObservableProperty]
    private int remainingRecoveryCodes;

    [ObservableProperty]
    private bool hasError;

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        isLoading = true;

        try
        {
            AppSettings settings = await settingsService.LoadAsync(cancellationToken);

            AutoLockMinutes = settings.AutoLockMinutes;
            ClipboardClearSeconds = settings.ClipboardClearSeconds;
            LockOnSessionLock = settings.LockOnSessionLock;
            EnableAnimations = settings.EnableAnimations;
            PasswordAgeWarningDays = settings.PasswordAgeWarningDays;
            SelectedTheme = settings.Theme;
            SelectedLanguage = settings.Language;
            RequiresRestart = false;

            RemainingRecoveryCodes = await vaultService.CountRemainingRecoveryCodesAsync(cancellationToken);
        }
        finally
        {
            isLoading = false;
        }
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        AppSettings settings = await settingsService.LoadAsync(cancellationToken);

        settings.AutoLockMinutes = AutoLockMinutes;
        settings.ClipboardClearSeconds = ClipboardClearSeconds;
        settings.LockOnSessionLock = LockOnSessionLock;
        settings.EnableAnimations = EnableAnimations;
        settings.PasswordAgeWarningDays = PasswordAgeWarningDays;
        settings.Theme = SelectedTheme;
        settings.Language = SelectedLanguage;

        await settingsService.SaveAsync(settings, cancellationToken);

        themeService.Apply(SelectedTheme);
        autoLockService.Configure(AutoLockMinutes);

        Report("Settings_Status_Saved", isError: false);
    }

    [RelayCommand]
    private async Task RegenerateRecoveryCodesAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            RecoveryCodeSet codes = await vaultService.RegenerateRecoveryCodesAsync(cancellationToken);
            RemainingRecoveryCodes = codes.Codes.Count;
            RecoveryCodesIssued?.Invoke(this, codes);
            Report("Settings_Status_RecoveryCodesIssued", isError: false);
        }
        catch (VaultLockedException)
        {
            Report("Settings_Error_VaultLocked", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Exports every entry to <paramref name="destinationPath"/> sealed with <paramref name="passphrase"/>.</summary>
    public async Task ExportAsync(string destinationPath, string passphrase, CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            await backupService.ExportAsync(destinationPath, passphrase.AsMemory(), cancellationToken);
            Report("Settings_Status_Exported", isError: false);
        }
        catch (ArgumentException)
        {
            Report("Settings_Error_WeakPassphrase", isError: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Report("Settings_Error_ExportFailed", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Imports an archive and returns the number of restored entries.</summary>
    public async Task<int> ImportAsync(string sourcePath, string passphrase, CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            int imported = await backupService.ImportAsync(sourcePath, passphrase.AsMemory(), cancellationToken);
            StatusMessage = localization.GetString("Settings_Status_Imported", imported);
            HasError = false;
            return imported;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or InvalidOperationException or VaultIntegrityException)
        {
            Report("Settings_Error_ImportFailed", isError: true);
            return 0;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Reads the product version from the running assembly. The informational version
    /// carries any build suffix after a "+", which is noise in the UI, so it is trimmed.
    /// </summary>
    private static string ResolveAppVersion()
    {
        Assembly assembly = typeof(SettingsViewModel).Assembly;

        string? informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(informational))
        {
            int suffix = informational.IndexOf('+');
            return suffix < 0 ? informational : informational[..suffix];
        }

        Version? version = assembly.GetName().Version;
        return version is null ? string.Empty : version.ToString(3);
    }

    /// <summary>Reads the developer credit stamped in by the AssemblyMetadata build item.</summary>
    private static string ResolveDeveloper()
    {
        foreach (AssemblyMetadataAttribute metadata in typeof(SettingsViewModel).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (string.Equals(metadata.Key, "Developer", StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(metadata.Value))
            {
                return metadata.Value;
            }
        }

        return typeof(SettingsViewModel).Assembly
            .GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? string.Empty;
    }

    private void Report(string messageKey, bool isError)
    {
        StatusMessage = localization.GetString(messageKey);
        HasError = isError;
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        if (!isLoading)
        {
            RequiresRestart = true;
        }
    }

    partial void OnSelectedThemeChanged(string value)
    {
        if (!isLoading)
        {
            themeService.Apply(value);
        }
    }
}
