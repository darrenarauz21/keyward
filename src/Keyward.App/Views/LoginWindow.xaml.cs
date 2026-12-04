using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Keyward.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace Keyward.App.Views;

/// <summary>Unlock window: first-run setup, unlock, credential rotation and recovery.</summary>
public sealed partial class LoginWindow : Window
{
    private const int WindowWidth = 560;
    private const int WindowHeight = 760;

    private readonly ILocalizationService localization;
    private readonly IClipboardService clipboard;

    public LoginWindow()
    {
        ViewModel = AppHost.Resolve<LoginViewModel>();
        localization = AppHost.Resolve<ILocalizationService>();
        clipboard = AppHost.Resolve<IClipboardService>();

        InitializeComponent();

        // Window is not a FrameworkElement, so compiled bindings cannot be used at
        // this level. The root grid carries the view model for classic bindings.
        RootGrid.DataContext = ViewModel;

        ViewModel.Unlocked += OnUnlocked;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;

        Title = localization.GetString("App_Name");
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        AppHost.Resolve<IThemeService>().Register(RootGrid);
        AppHost.Resolve<IDialogService>().SetHost(RootGrid);

        UpdateSubtitle();
        WindowSizing.Resize(this, WindowWidth, WindowHeight);

        Activated += OnActivated;
        Closed += OnClosed;
    }

    public LoginViewModel ViewModel { get; }

    private async void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        Activated -= OnActivated;
        await ViewModel.InitializeAsync(CancellationToken.None);
        SyncMethodSelector();
        SecretBox.Focus(FocusState.Programmatic);
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        ViewModel.Unlocked -= OnUnlocked;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ClearSecretBoxes();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LoginViewModel.Step) or nameof(LoginViewModel.SelectedMode))
        {
            UpdateSubtitle();
        }
    }

    private void UpdateSubtitle() => SubtitleText.Text = ViewModel.Step switch
    {
        LoginStep.ChooseMethod => localization.GetString("Login_Subtitle_FirstRun"),
        LoginStep.Enroll => localization.GetString("Login_Subtitle_Enroll"),
        LoginStep.RecoveryCodes => localization.GetString("Login_Subtitle_RecoveryCodes"),
        LoginStep.Recover => localization.GetString("Login_Subtitle_Recover"),
        LoginStep.Rotate => localization.GetString("Login_Subtitle_Rotate"),
        _ => localization.GetString("Login_Subtitle"),
    };

    private void SyncMethodSelector() => MethodSelector.SelectedIndex = ViewModel.SelectedMode switch
    {
        VaultAuthMode.WindowsPassword => 0,
        VaultAuthMode.WindowsHello => 1,
        _ => 2,
    };

    private void OnMethodSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectedMode = MethodSelector.SelectedIndex switch
        {
            0 => VaultAuthMode.WindowsPassword,
            1 => VaultAuthMode.WindowsHello,
            _ => VaultAuthMode.ApplicationPin,
        };

    private void OnSecretChanged(object sender, RoutedEventArgs e) =>
        ViewModel.Secret = SecretBox.Password;

    private void OnEnrollSecretChanged(object sender, RoutedEventArgs e) =>
        ViewModel.Secret = EnrollSecretBox.Password;

    private void OnEnrollConfirmChanged(object sender, RoutedEventArgs e) =>
        ViewModel.ConfirmSecret = EnrollConfirmBox.Password;

    private void OnPreviousSecretChanged(object sender, RoutedEventArgs e) =>
        ViewModel.PreviousSecret = PreviousSecretBox.Password;

    private void OnRotateSecretChanged(object sender, RoutedEventArgs e) =>
        ViewModel.Secret = RotateSecretBox.Password;

    private void OnRecoverSecretChanged(object sender, RoutedEventArgs e) =>
        ViewModel.Secret = RecoverSecretBox.Password;

    private void OnRecoverConfirmChanged(object sender, RoutedEventArgs e) =>
        ViewModel.ConfirmSecret = RecoverConfirmBox.Password;

    private void OnSecretKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
        {
            return;
        }

        e.Handled = true;

        if (ViewModel.UnlockCommand.CanExecute(null))
        {
            ViewModel.UnlockCommand.Execute(null);
        }
    }

    private void OnCopyRecoveryCodes(object sender, RoutedEventArgs e) =>
        clipboard.CopyPlain(ViewModel.RecoveryCodesText);

    private async void OnSaveRecoveryCodes(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = "keyward-recovery-codes",
        };

        picker.FileTypeChoices.Add(localization.GetString("Recovery_FileType"), [".txt"]);

        // Unpackaged pickers must be bound to a window handle.
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));

        StorageFile? file = await picker.PickSaveFileAsync();

        if (file is not null)
        {
            await FileIO.WriteTextAsync(file, ViewModel.RecoveryCodesText);
        }
    }

    private void OnUnlocked(object? sender, EventArgs e)
    {
        ViewModel.Unlocked -= OnUnlocked;
        ClearSecretBoxes();
        ((App)Application.Current).ShowShellWindow();
    }

    private void ClearSecretBoxes()
    {
        SecretBox.Password = string.Empty;
        EnrollSecretBox.Password = string.Empty;
        EnrollConfirmBox.Password = string.Empty;
        PreviousSecretBox.Password = string.Empty;
        RotateSecretBox.Password = string.Empty;
        RecoverSecretBox.Password = string.Empty;
        RecoverConfirmBox.Password = string.Empty;
    }
}
