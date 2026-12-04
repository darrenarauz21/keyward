using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>
/// What a received file claims, shown before any of it enters the vault.
///
/// Importing stays disabled until the user confirms they know who sent it. The
/// engine can prove the file was signed by some key; only a person can say that key
/// belongs to the colleague they think it does.
/// </summary>
public sealed partial class ShareReceiveDialog : ContentDialog
{
    public ShareReceiveDialog(ShareFilePreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);

        InitializeComponent();

        ILocalizationService localization = AppHost.Resolve<ILocalizationService>();

        if (!preview.IsForThisVault)
        {
            // Sealed to another identity: there is nothing to show and nothing to do.
            NotForYouBar.IsOpen = true;
            DetailsPanel.Visibility = Visibility.Collapsed;
            IsPrimaryButtonEnabled = false;
            return;
        }

        SenderText.Text = preview.KnownSender?.Name
            ?? localization.GetString("Share_Receive_UnknownSender");

        CountText.Text = localization.GetString("Share_Receive_EntryCount", preview.EntryCount);
        FingerprintText.Text = preview.Fingerprint;

        StrangerBar.IsOpen = preview.KnownSender is null;
        UnverifiedBar.IsOpen = preview.KnownSender is { IsVerified: false };

        IsPrimaryButtonEnabled = false;
    }

    private void OnConfirmationChanged(object sender, RoutedEventArgs e) =>
        IsPrimaryButtonEnabled = ConfirmCheckBox.IsChecked == true;
}
