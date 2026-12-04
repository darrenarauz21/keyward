using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Keyward.Core.Models;
using Keyward.Core.Net;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Keyward.App.Views;

/// <summary>Devices running Keyward on this network: pairing, sharing and unpairing.</summary>
public sealed partial class LanPage : Page
{
    private readonly IDialogService dialogService;
    private readonly ILocalizationService localization;

    public LanPage()
    {
        ViewModel = AppHost.Resolve<LanViewModel>();
        dialogService = AppHost.Resolve<IDialogService>();
        localization = AppHost.Resolve<ILocalizationService>();

        InitializeComponent();
    }

    public LanViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        ViewModel.PairingRequested += OnPairingRequested;

        await UiFailureBoundary.GuardAsync(
            "LanPage.Start",
            () => ViewModel.StartAsync(CancellationToken.None));
    }

    /// <summary>
    /// Leaving the screen stops the beacon. Announcing "this machine holds a vault" is
    /// a small disclosure, and there is no reason to keep making it while the user is
    /// somewhere else in the application.
    /// </summary>
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);

        ViewModel.PairingRequested -= OnPairingRequested;
        ViewModel.Stop();
    }

    /// <summary>This machine started the pairing.</summary>
    private async void OnPairClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Lan.Pair", async () =>
        {
            if (ViewModel.SelectedDevice is not { } device)
            {
                return;
            }

            using LanPairingSession session = await ViewModel.BeginPairingAsync(
                device,
                CancellationToken.None);

            await RunPairingAsync(session, device.Address);
        });

    /// <summary>Another machine started it. The dialog is the same either way.</summary>
    private async void OnPairingRequested(object? sender, LanPairingSession session) =>
        await UiFailureBoundary.GuardAsync("Lan.IncomingPair", async () =>
        {
            using (session)
            {
                await RunPairingAsync(session, address: null);
            }
        });

    private async Task RunPairingAsync(LanPairingSession session, string? address)
    {
        var dialog = new LanPairingDialog(session, address);

        if (await dialogService.ShowAsync(dialog) != ContentDialogResult.Primary)
        {
            await session.RejectAsync(CancellationToken.None);
            return;
        }

        PairingOutcome outcome = await session.ConfirmAsync(
            dialog.ContactName,
            CancellationToken.None);

        if (outcome == PairingOutcome.Paired)
        {
            await ViewModel.CompletePairingAsync(dialog.ContactName, CancellationToken.None);
            return;
        }

        // Every other outcome ends with nothing saved, which the user has to be told:
        // a pairing that quietly did not happen is worse than one that failed loudly.
        ViewModel.StatusMessage = localization.GetString(outcome switch
        {
            PairingOutcome.RejectedByPeer => "Lan_Status_Rejected",
            PairingOutcome.CodeMismatch => "Lan_Status_Mismatch",
            _ => "Lan_Status_Abandoned",
        });
    }

    /// <summary>
    /// Sharing is always a deliberate choice of entries. Nothing is sent by default and
    /// there is no "share everything": the dialog opens with an empty selection.
    /// </summary>
    private async void OnShareClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Lan.Share", async () =>
        {
            if (ViewModel.SelectedDevice is not { Contact: not null } device)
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

            var dialog = new ShareSendDialog(
                new ContactListItem(device.Contact!, localization),
                entries);

            if (await dialogService.ShowAsync(dialog) == ContentDialogResult.Primary)
            {
                await ViewModel.SendAsync(device, dialog.SelectedIds, CancellationToken.None);
            }
        });

    private async void OnRevokeClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("Lan.Revoke", async () =>
        {
            if (ViewModel.SelectedDevice is not { Contact: not null } device)
            {
                return;
            }

            bool confirmed = await dialogService.ShowConfirmationAsync(
                "Lan_Revoke_Title",
                "Lan_Revoke_Message",
                "Lan_Revoke_Confirm",
                "Common_Cancel");

            if (confirmed)
            {
                await ViewModel.RevokeAsync(device, CancellationToken.None);
            }
        });
}
