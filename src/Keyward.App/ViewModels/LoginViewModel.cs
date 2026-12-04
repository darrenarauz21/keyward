using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>Steps of the unlock and first-run flow.</summary>
public enum LoginStep
{
    Loading,

    /// <summary>An existing vault is asking for its credential.</summary>
    Unlock,

    /// <summary>First run: the user picks how the vault will be protected.</summary>
    ChooseMethod,

    /// <summary>First run: the user enrols the chosen method.</summary>
    Enroll,

    /// <summary>The generated recovery codes are shown once.</summary>
    RecoveryCodes,

    /// <summary>The user is opening the vault with a recovery code.</summary>
    Recover,

    /// <summary>The Windows secret changed and the stored key must be re-sealed.</summary>
    Rotate,
}

/// <summary>
/// Drives the unlock screen and the first-run setup. Secrets live in this view model
/// only for the duration of an attempt and are cleared immediately afterwards.
/// </summary>
public sealed partial class LoginViewModel : ObservableViewModel
{
    private readonly IVaultService vaultService;
    private readonly IWindowsCredentialValidator credentialValidator;
    private readonly ILocalizationService localization;

    private AuthMethodAvailability availability = new(false, false);

    public LoginViewModel(
        IVaultService vaultService,
        IWindowsCredentialValidator credentialValidator,
        ILocalizationService localization)
    {
        this.vaultService = vaultService;
        this.credentialValidator = credentialValidator;
        this.localization = localization;

        AccountName = $"{credentialValidator.CurrentDomain}\\{credentialValidator.CurrentUserName}";
    }

    /// <summary>Raised once the vault has been opened and the user may proceed.</summary>
    public event EventHandler? Unlocked;

    public string AccountName { get; }

    public ObservableCollection<string> RecoveryCodes { get; } = [];

    [ObservableProperty]
    private LoginStep step = LoginStep.Loading;

    [ObservableProperty]
    private VaultAuthMode selectedMode = VaultAuthMode.ApplicationPin;

    [ObservableProperty]
    private string secret = string.Empty;

    [ObservableProperty]
    private string confirmSecret = string.Empty;

    [ObservableProperty]
    private string previousSecret = string.Empty;

    [ObservableProperty]
    private string recoveryCode = string.Empty;

    [ObservableProperty]
    private bool hasError;

    [ObservableProperty]
    private bool isWindowsPasswordAvailable;

    [ObservableProperty]
    private bool isWindowsHelloAvailable;

    /// <summary>True when the active method needs a typed secret rather than a system prompt.</summary>
    public bool RequiresTypedSecret => SelectedMode != VaultAuthMode.WindowsHello;

    public bool IsLoadingStep => Step == LoginStep.Loading;

    public bool IsUnlockStep => Step == LoginStep.Unlock;

    public bool IsChooseMethodStep => Step == LoginStep.ChooseMethod;

    public bool IsEnrollStep => Step == LoginStep.Enroll;

    public bool IsRecoveryCodesStep => Step == LoginStep.RecoveryCodes;

    public bool IsRecoverStep => Step == LoginStep.Recover;

    public bool IsRotateStep => Step == LoginStep.Rotate;

    /// <summary>Shows the secret box on the steps that read one.</summary>
    public bool IsSecretVisible =>
        RequiresTypedSecret && Step is LoginStep.Unlock or LoginStep.Rotate;

    public bool IsHelloPromptVisible =>
        !RequiresTypedSecret && Step is LoginStep.Unlock or LoginStep.Enroll;

    public string SecretLabel => localization.GetString(
        SelectedMode == VaultAuthMode.WindowsPassword ? "Login_Password" : "Login_Pin");

    public string MethodDescription => localization.GetString($"Method_{SelectedMode}_Description");

    [RelayCommand]
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            availability = await vaultService.DetectMethodsAsync(cancellationToken);
            IsWindowsPasswordAvailable = availability.WindowsPasswordAvailable;
            IsWindowsHelloAvailable = availability.WindowsHelloAvailable;

            VaultAuthMode? configured = await vaultService.GetConfiguredModeAsync(cancellationToken);

            if (configured is { } mode)
            {
                SelectedMode = mode;
                Step = LoginStep.Unlock;
            }
            else
            {
                SelectedMode = availability.PreferredMode;
                Step = LoginStep.ChooseMethod;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Fail("Login_Error_Unexpected");
            Step = LoginStep.ChooseMethod;
        }
        finally
        {
            IsBusy = false;
            RaiseStepDependentProperties();
        }
    }

    [RelayCommand]
    private async Task UnlockAsync(CancellationToken cancellationToken)
    {
        if (IsBusy)
        {
            return;
        }

        ResetError();
        IsBusy = true;

        try
        {
            UnlockResult result = await vaultService.UnlockAsync(BuildCredential(Secret), cancellationToken);
            HandleUnlockResult(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Fail("Login_Error_Unexpected");
        }
        finally
        {
            Secret = string.Empty;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RotateAsync(CancellationToken cancellationToken)
    {
        if (IsBusy)
        {
            return;
        }

        ResetError();
        IsBusy = true;

        try
        {
            UnlockResult result = await vaultService.RotateProtectionAsync(
                BuildCredential(PreviousSecret),
                BuildCredential(Secret),
                cancellationToken);

            HandleUnlockResult(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Fail("Login_Error_Unexpected");
        }
        finally
        {
            Secret = string.Empty;
            PreviousSecret = string.Empty;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ContinueSetup()
    {
        ResetError();
        Step = LoginStep.Enroll;
    }

    [RelayCommand]
    private async Task CreateVaultAsync(CancellationToken cancellationToken)
    {
        if (IsBusy)
        {
            return;
        }

        ResetError();

        if (RequiresTypedSecret)
        {
            if (!string.Equals(Secret, ConfirmSecret, StringComparison.Ordinal))
            {
                Fail("Login_Error_SecretMismatch");
                return;
            }

            if (SelectedMode == VaultAuthMode.ApplicationPin && !PinPolicy.IsAcceptable(Secret))
            {
                Fail("Login_Error_WeakPin");
                return;
            }
        }

        IsBusy = true;

        try
        {
            VaultInitializationResult result = await vaultService.InitializeAsync(
                BuildCredential(Secret),
                cancellationToken);

            if (!result.IsSuccess)
            {
                HandleUnlockResult(result.Result);
                return;
            }

            ShowRecoveryCodes(result.RecoveryCodes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Fail("Login_Error_Unexpected");
        }
        finally
        {
            Secret = string.Empty;
            ConfirmSecret = string.Empty;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void StartRecovery()
    {
        ResetError();
        Step = LoginStep.Recover;
        RaiseStepDependentProperties();
    }

    [RelayCommand]
    private void CancelRecovery()
    {
        ResetError();
        RecoveryCode = string.Empty;
        Step = LoginStep.Unlock;
        RaiseStepDependentProperties();
    }

    [RelayCommand]
    private async Task CompleteRecoveryAsync(CancellationToken cancellationToken)
    {
        if (IsBusy)
        {
            return;
        }

        ResetError();

        if (RequiresTypedSecret && !string.Equals(Secret, ConfirmSecret, StringComparison.Ordinal))
        {
            Fail("Login_Error_SecretMismatch");
            return;
        }

        if (SelectedMode == VaultAuthMode.ApplicationPin && !PinPolicy.IsAcceptable(Secret))
        {
            Fail("Login_Error_WeakPin");
            return;
        }

        IsBusy = true;

        try
        {
            UnlockResult result = await vaultService.RecoverAsync(
                RecoveryCode.AsMemory(),
                BuildCredential(Secret),
                cancellationToken);

            if (!result.IsSuccess)
            {
                HandleUnlockResult(result);
                return;
            }

            // The redeemed code is spent, so the remaining set is replaced right away.
            RecoveryCodeSet codes = await vaultService.RegenerateRecoveryCodesAsync(cancellationToken);
            ShowRecoveryCodes(codes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Fail("Login_Error_Unexpected");
        }
        finally
        {
            Secret = string.Empty;
            ConfirmSecret = string.Empty;
            RecoveryCode = string.Empty;
            IsBusy = false;
        }
    }

    /// <summary>Confirms the codes were written down and hands control to the shell.</summary>
    [RelayCommand]
    private void AcknowledgeRecoveryCodes()
    {
        RecoveryCodes.Clear();
        Unlocked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The recovery codes as a plain block, for the copy and save actions.</summary>
    public string RecoveryCodesText => string.Join(Environment.NewLine, RecoveryCodes);

    private VaultCredential BuildCredential(string secretValue) => SelectedMode switch
    {
        VaultAuthMode.WindowsPassword => VaultCredential.WindowsPassword(secretValue.AsMemory()),
        VaultAuthMode.WindowsHello => VaultCredential.WindowsHello(),
        _ => VaultCredential.ApplicationPin(secretValue.AsMemory()),
    };

    private void ShowRecoveryCodes(RecoveryCodeSet codes)
    {
        RecoveryCodes.Clear();

        foreach (string code in codes.Codes)
        {
            RecoveryCodes.Add(code);
        }

        Step = codes.HasCodes ? LoginStep.RecoveryCodes : LoginStep.Unlock;

        if (!codes.HasCodes)
        {
            Unlocked?.Invoke(this, EventArgs.Empty);
        }

        OnPropertyChanged(nameof(RecoveryCodesText));
        RaiseStepDependentProperties();
    }

    private void HandleUnlockResult(UnlockResult result)
    {
        switch (result.Status)
        {
            case UnlockStatus.Success:
                Unlocked?.Invoke(this, EventArgs.Empty);
                break;

            case UnlockStatus.PasswordRotationRequired:
                Step = LoginStep.Rotate;
                Fail("Login_Error_RotationRequired");
                RaiseStepDependentProperties();
                break;

            case UnlockStatus.InvalidCredentials:
                Fail("Login_Error_InvalidSecret");
                break;

            case UnlockStatus.PinRejected:
                Fail("Login_Error_WeakPin");
                break;

            case UnlockStatus.InvalidRecoveryCode:
                Fail("Login_Error_InvalidRecoveryCode");
                break;

            case UnlockStatus.AccountUnavailable:
                Fail("Login_Error_AccountUnavailable");
                break;

            case UnlockStatus.MethodUnavailable:
                Fail("Login_Error_MethodUnavailable");
                break;

            case UnlockStatus.Cancelled:
                Fail("Login_Error_Cancelled");
                break;

            case UnlockStatus.ForeignVault:
                Fail("Login_Error_ForeignVault");
                break;

            case UnlockStatus.VaultCorrupted:
                Fail("Login_Error_Corrupted");
                break;

            default:
                Fail("Login_Error_Unexpected");
                break;
        }
    }

    private void ResetError()
    {
        HasError = false;
        ClearStatus();
    }

    private void Fail(string messageKey)
    {
        StatusMessage = localization.GetString(messageKey);
        HasError = true;
    }

    partial void OnStepChanged(LoginStep value) => RaiseStepDependentProperties();

    partial void OnSelectedModeChanged(VaultAuthMode value) => RaiseStepDependentProperties();

    private void RaiseStepDependentProperties()
    {
        OnPropertyChanged(nameof(RequiresTypedSecret));
        OnPropertyChanged(nameof(IsLoadingStep));
        OnPropertyChanged(nameof(IsUnlockStep));
        OnPropertyChanged(nameof(IsChooseMethodStep));
        OnPropertyChanged(nameof(IsEnrollStep));
        OnPropertyChanged(nameof(IsRecoveryCodesStep));
        OnPropertyChanged(nameof(IsRecoverStep));
        OnPropertyChanged(nameof(IsRotateStep));
        OnPropertyChanged(nameof(IsSecretVisible));
        OnPropertyChanged(nameof(IsHelloPromptVisible));
        OnPropertyChanged(nameof(SecretLabel));
        OnPropertyChanged(nameof(MethodDescription));
    }
}
