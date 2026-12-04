using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Keyward.App.Views;

/// <summary>Sharing entries with colleagues: identity, contacts, transfers and history.</summary>
public sealed partial class SharePage : Page
{
    private const string ShareExtension = ".klshare";
    private const string CardExtension = ".klid";

    private readonly IDialogService dialogService;
    private readonly ILocalizationService localization;

    public SharePage()
    {
        ViewModel = AppHost.Resolve<ShareViewModel>();
        dialogService = AppHost.Resolve<IDialogService>();
        localization = AppHost.Resolve<ILocalizationService>();

        InitializeComponent();
    }

    public ShareViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await UiFailureBoundary.GuardAsync("SharePage.Load", () => ViewModel.LoadAsync(CancellationToken.None));
    }

    // -------------------------------------------------------------------- identity

    private async void OnExportCardClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Share.ExportCard", async () =>
        {
            var dialog = new TextPromptDialog("Share_Card_Title", "Share_Card_Explanation", "Share_Card_Label");

            if (await dialogService.ShowAsync(dialog) != ContentDialogResult.Primary)
            {
                return;
            }

            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = "keyward-identity",
            };

            picker.FileTypeChoices.Add(localization.GetString("Share_Card_FileType"), [CardExtension]);
            InitializePicker(picker);

            StorageFile? file = await picker.PickSaveFileAsync();

            if (file is not null)
            {
                await ViewModel.ExportCardAsync(file.Path, dialog.Value, CancellationToken.None);
                ViewModel.StatusMessage = localization.GetString("Share_Status_CardExported");
            }
        });

    private async void OnRotateClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Share.Rotate", async () =>
        {
            // Rotating is meant to be disruptive, so the confirmation says exactly
            // what breaks rather than asking a vague "are you sure".
            bool confirmed = await dialogService.ShowConfirmationAsync(
                "Share_Rotate_Title",
                "Share_Rotate_Message",
                "Share_Rotate_Confirm",
                "Common_Cancel");

            if (confirmed)
            {
                await ViewModel.RotateIdentityAsync(CancellationToken.None);
            }
        });

    // -------------------------------------------------------------------- contacts

    private async void OnAddContactClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Share.AddContact", async () =>
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add(CardExtension);
            InitializePicker(picker);

            StorageFile? file = await picker.PickSingleFileAsync();

            if (file is null)
            {
                return;
            }

            IdentityCard card = await ViewModel.ReadCardAsync(file.Path, CancellationToken.None);

            // The label inside the card is the sender's own claim, so it is offered as
            // a suggestion the user can overwrite, never accepted silently.
            var dialog = new TextPromptDialog(
                "Share_AddContact_Title",
                "Share_AddContact_Explanation",
                "Share_AddContact_Name")
            {
                Value = card.Label,
            };

            if (await dialogService.ShowAsync(dialog) != ContentDialogResult.Primary
                || string.IsNullOrWhiteSpace(dialog.Value))
            {
                return;
            }

            await ViewModel.AddContactAsync(dialog.Value, card.PublicKeys, CancellationToken.None);
        });

    private async void OnVerifyClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Share.Verify", async () =>
        {
            if (ViewModel.SelectedContact is not { } contact)
            {
                return;
            }

            string fingerprint = await ViewModel.GetPairFingerprintAsync(contact.Id, CancellationToken.None);
            var dialog = new ContactVerificationDialog(contact.Name, fingerprint);

            if (await dialogService.ShowAsync(dialog) == ContentDialogResult.Primary)
            {
                await ViewModel.MarkVerifiedAsync(contact.Id, CancellationToken.None);
            }
        });

    private async void OnRotationListClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Share.RotationList", async () =>
        {
            if (ViewModel.SelectedContact is not { } contact)
            {
                return;
            }

            IReadOnlyList<ShareHistoryItem> toRotate =
                await ViewModel.GetRotationListAsync(contact.Id, CancellationToken.None);

            await dialogService.ShowAsync(new RotationListDialog(contact.Name, toRotate));
        });

    private async void OnDeleteContactClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Share.DeleteContact", async () =>
        {
            if (ViewModel.SelectedContact is not { } contact)
            {
                return;
            }

            bool confirmed = await dialogService.ShowConfirmationAsync(
                "Share_DeleteContact_Title",
                "Share_DeleteContact_Message",
                "Common_Delete",
                "Common_Cancel");

            if (confirmed)
            {
                await ViewModel.DeleteContactAsync(contact.Id, CancellationToken.None);
            }
        });

    // ------------------------------------------------------------ send and receive

    private async void OnSendClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Share.Send", async () =>
        {
            if (ViewModel.SelectedContact is not { } contact)
            {
                return;
            }

            IReadOnlyList<CredentialEntry> entries =
                await ViewModel.GetSendableEntriesAsync(CancellationToken.None);

            if (entries.Count == 0)
            {
                await dialogService.ShowMessageAsync("Share_Send_Title", "Share_Send_NothingToSend");
                return;
            }

            var dialog = new ShareSendDialog(contact, entries);

            if (await dialogService.ShowAsync(dialog) != ContentDialogResult.Primary)
            {
                return;
            }

            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = $"keyward-{DateTimeOffset.Now:yyyyMMdd-HHmm}",
            };

            picker.FileTypeChoices.Add(localization.GetString("Share_FileType"), [ShareExtension]);
            InitializePicker(picker);

            StorageFile? file = await picker.PickSaveFileAsync();

            if (file is not null)
            {
                await ViewModel.SendAsync(file.Path, contact.Id, dialog.SelectedIds, CancellationToken.None);
            }
        });

    private async void OnReceiveClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Share.Receive", async () =>
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add(ShareExtension);
            InitializePicker(picker);

            StorageFile? file = await picker.PickSingleFileAsync();

            if (file is null)
            {
                return;
            }

            // Inspected first: who sent it is shown, and confirmed, before a single
            // entry reaches the vault.
            ShareFilePreview preview = await ViewModel.InspectAsync(file.Path, CancellationToken.None);

            if (await dialogService.ShowAsync(new ShareReceiveDialog(preview)) != ContentDialogResult.Primary)
            {
                return;
            }

            await ViewModel.ReceiveAsync(file.Path, CancellationToken.None);
        });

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
