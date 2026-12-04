using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Keyward.App.Views;

/// <summary>Deleted entries, and the only route back from a deletion.</summary>
public sealed partial class TrashPage : Page
{
    private readonly IDialogService dialogs;

    public TrashPage()
    {
        ViewModel = AppHost.Resolve<TrashViewModel>();
        dialogs = AppHost.Resolve<IDialogService>();

        InitializeComponent();
    }

    public TrashViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await UiFailureBoundary.GuardAsync("TrashPage.Load", () => ViewModel.LoadAsync(CancellationToken.None));
    }

    /// <summary>
    /// Erasing one entry. Confirmed because this is the point where the encrypted
    /// payload actually goes away, and the trash is what made deletion reversible.
    /// </summary>
    private async void OnEraseSelectedClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedItem is null)
        {
            return;
        }

        bool confirmed = await dialogs.ShowConfirmationAsync(
            "Trash_Confirm_Erase_Title",
            "Trash_Confirm_Erase_Message",
            "Trash_Confirm_Erase_Action",
            "Common_Cancel");

        if (confirmed)
        {
            await UiFailureBoundary.GuardAsync(
                "TrashPage.Erase",
                () => ViewModel.DeletePermanentlyAsync(CancellationToken.None));
        }
    }

    private async void OnEmptyClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.HasItems)
        {
            return;
        }

        bool confirmed = await dialogs.ShowConfirmationAsync(
            "Trash_Confirm_Empty_Title",
            "Trash_Confirm_Empty_Message",
            "Trash_Confirm_Empty_Action",
            "Common_Cancel");

        if (confirmed)
        {
            await UiFailureBoundary.GuardAsync(
                "TrashPage.Empty",
                () => ViewModel.EmptyAsync(CancellationToken.None));
        }
    }
}
