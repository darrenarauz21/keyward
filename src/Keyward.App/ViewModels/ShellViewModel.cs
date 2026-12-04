using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.Core.Abstractions;

namespace Keyward.App.ViewModels;

/// <summary>State shared by the shell window: lock status, clipboard countdown and navigation.</summary>
public sealed partial class ShellViewModel : ObservableViewModel
{
    private readonly IVaultService vaultService;
    private readonly IVaultSession session;
    private readonly IAutoLockService autoLockService;
    private readonly IClipboardService clipboardService;
    private readonly IWindowsCredentialValidator credentialValidator;

    public ShellViewModel(
        IVaultService vaultService,
        IVaultSession session,
        IAutoLockService autoLockService,
        IClipboardService clipboardService,
        IWindowsCredentialValidator credentialValidator)
    {
        this.vaultService = vaultService;
        this.session = session;
        this.autoLockService = autoLockService;
        this.clipboardService = clipboardService;
        this.credentialValidator = credentialValidator;

        this.clipboardService.CountdownChanged += OnClipboardCountdownChanged;
        this.autoLockService.Timeout += OnAutoLockTimeout;
    }

    /// <summary>Raised when the vault has been locked and the shell must return to the login screen.</summary>
    public event EventHandler? LockRequested;

    public string AccountName => $"{credentialValidator.CurrentDomain}\\{credentialValidator.CurrentUserName}";

    [ObservableProperty]
    private int clipboardSecondsRemaining;

    public bool IsClipboardCountdownVisible => ClipboardSecondsRemaining > 0;

    [RelayCommand]
    private void Lock()
    {
        clipboardService.ClearNow();
        autoLockService.Suspend();
        vaultService.Lock();
        LockRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ReportActivity() => autoLockService.ReportActivity();

    public bool IsUnlocked => session.IsUnlocked;

    private void OnClipboardCountdownChanged(object? sender, int seconds)
    {
        ClipboardSecondsRemaining = seconds;
        OnPropertyChanged(nameof(IsClipboardCountdownVisible));
    }

    private void OnAutoLockTimeout(object? sender, EventArgs e)
    {
        DiagnosticsLog.Record("Lock", "inactividad");
        Lock();
    }
}
