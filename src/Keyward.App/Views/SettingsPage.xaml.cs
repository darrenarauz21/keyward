using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Keyward.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Keyward.App.Views;

/// <summary>Preferences, encrypted import and export, and recovery codes.</summary>
public sealed partial class SettingsPage : Page
{
    private const string ArchiveExtension = ".klbk";

    private readonly IDialogService dialogService;
    private readonly ILocalizationService localization;

    private bool isSyncingSelectors;

    public SettingsPage()
    {
        ViewModel = AppHost.Resolve<SettingsViewModel>();
        dialogService = AppHost.Resolve<IDialogService>();
        localization = AppHost.Resolve<ILocalizationService>();

        InitializeComponent();

        ViewModel.RecoveryCodesIssued += OnRecoveryCodesIssued;
        Unloaded += OnUnloaded;
    }

    public SettingsViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        await ViewModel.LoadAsync(CancellationToken.None);
        SyncSelectors();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.RecoveryCodesIssued -= OnRecoveryCodesIssued;
        Unloaded -= OnUnloaded;
    }

    private void SyncSelectors()
    {
        isSyncingSelectors = true;

        try
        {
            ThemeSelector.SelectedIndex = ViewModel.SelectedTheme switch
            {
                "Light" => 1,
                "Dark" => 2,
                _ => 0,
            };

            LanguageSelector.SelectedIndex = ViewModel.SelectedLanguage switch
            {
                "en-US" => 1,
                "es-ES" => 2,
                _ => 0,
            };
        }
        finally
        {
            isSyncingSelectors = false;
        }
    }

    private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (isSyncingSelectors)
        {
            return;
        }

        ViewModel.SelectedTheme = ThemeSelector.SelectedIndex switch
        {
            1 => "Light",
            2 => "Dark",
            _ => "Default",
        };
    }

    private void OnLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (isSyncingSelectors)
        {
            return;
        }

        ViewModel.SelectedLanguage = LanguageSelector.SelectedIndex switch
        {
            1 => "en-US",
            2 => "es-ES",
            _ => string.Empty,
        };
    }

    private async void OnExportClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new PassphraseDialog("Backup_ExportExplanation", requiresConfirmation: true);

        if (await dialogService.ShowAsync(dialog) != ContentDialogResult.Primary)
        {
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"keyward-{DateTimeOffset.Now:yyyyMMdd-HHmm}",
        };

        picker.FileTypeChoices.Add(localization.GetString("Backup_FileType"), [ArchiveExtension]);
        InitializePicker(picker);

        StorageFile? file = await picker.PickSaveFileAsync();

        if (file is not null)
        {
            await ViewModel.ExportAsync(file.Path, dialog.Passphrase, CancellationToken.None);
        }
    }

    private async void OnImportClicked(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(ArchiveExtension);
        InitializePicker(picker);

        StorageFile? file = await picker.PickSingleFileAsync();

        if (file is null)
        {
            return;
        }

        var dialog = new PassphraseDialog("Backup_ImportExplanation", requiresConfirmation: false);

        if (await dialogService.ShowAsync(dialog) != ContentDialogResult.Primary)
        {
            return;
        }

        await ViewModel.ImportAsync(file.Path, dialog.Passphrase, CancellationToken.None);
    }

    private async void OnRecoveryCodesIssued(object? sender, RecoveryCodeSet codes) =>
        await dialogService.ShowAsync(new RecoveryCodesDialog(codes));

    /// <summary>Unpackaged pickers must be bound to the window handle before they are shown.</summary>
    private static void InitializePicker(object picker)
    {
        Window window = ((App)Application.Current).ActiveWindow
            ?? throw new InvalidOperationException("No active window is available.");

        WinRT.Interop.InitializeWithWindow.Initialize(
            picker,
            WinRT.Interop.WindowNative.GetWindowHandle(window));
    }
}
