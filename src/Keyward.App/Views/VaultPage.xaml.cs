using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Keyward.Core.Models;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Keyward.App.Views;

/// <summary>Vault browser: list, details and entry actions.</summary>
public sealed partial class VaultPage : Page
{
    private readonly IDialogService dialogService;

    /// <summary>
    /// The one-time code is a function of the clock, so nothing in the model raises a
    /// change on its own. The view owns the tick, and only while it is on screen.
    /// </summary>
    private readonly DispatcherQueueTimer totpTimer;

    public VaultPage()
    {
        ViewModel = AppHost.Resolve<VaultViewModel>();
        dialogService = AppHost.Resolve<IDialogService>();

        InitializeComponent();

        totpTimer = DispatcherQueue.CreateTimer();
        totpTimer.Interval = TimeSpan.FromSeconds(1);
        totpTimer.Tick += OnTotpTick;

        ViewModel.EditRequested += OnEditRequested;
        Unloaded += OnUnloaded;
    }

    public VaultViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        await UiFailureBoundary.GuardAsync(
            "VaultPage.Load",
            () => ViewModel.LoadAsync(CancellationToken.None));

        totpTimer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        totpTimer.Stop();
        totpTimer.Tick -= OnTotpTick;

        ViewModel.EditRequested -= OnEditRequested;
        Unloaded -= OnUnloaded;
    }

    private void OnTotpTick(DispatcherQueueTimer sender, object args) => ViewModel.RefreshTotp();

    private async void OnEditRequested(object? sender, CredentialEntry? entry) =>
        await UiFailureBoundary.GuardAsync("VaultPage.Edit", async () =>
        {
            var editor = new EntryEditorDialog();
            await editor.LoadAsync(entry);

            if (await dialogService.ShowAsync(editor) != ContentDialogResult.Primary)
            {
                return;
            }

            if (editor.SavedEntry is { } saved)
            {
                ViewModel.ApplyEntryChange(saved);
            }
        });

    private async void OnManageFoldersClick(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("VaultPage.Folders", async () =>
        {
            var dialog = new FolderManagerDialog();
            await dialog.LoadAsync();
            await dialogService.ShowAsync(dialog);

            // A rename or a deletion changes what the filter should offer and, for a
            // deletion, which entries still belong to a folder at all.
            if (dialog.FoldersChanged)
            {
                await ViewModel.LoadAsync(CancellationToken.None);
            }
        });

    private async void OnDeleteClicked(object sender, RoutedEventArgs e) =>
        await UiFailureBoundary.GuardAsync("VaultPage.Delete", async () =>
        {
            bool confirmed = await dialogService.ShowConfirmationAsync(
                "Vault_Delete_Title",
                "Vault_Delete_Message",
                "Common_Delete",
                "Common_Cancel");

            if (confirmed && ViewModel.DeleteEntryCommand.CanExecute(null))
            {
                await ViewModel.DeleteEntryCommand.ExecuteAsync(null);
            }
        });
}
