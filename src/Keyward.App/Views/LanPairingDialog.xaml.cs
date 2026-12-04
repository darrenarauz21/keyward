using Keyward.Core.Net;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>
/// The digits, shown identically on both machines.
///
/// The same dialog serves the side that started the pairing and the side that was
/// asked, on purpose. Both screens display the code and both people have to say it
/// matches, because a design where only one side checks leaves the other side able to
/// be paired with someone in the middle who simply forged an approval. Typing a code
/// your own screen is already showing proves nothing; comparing it against the other
/// screen is the whole of the security.
/// </summary>
public sealed partial class LanPairingDialog : ContentDialog
{
    public LanPairingDialog(LanPairingSession session, string? address)
    {
        ArgumentNullException.ThrowIfNull(session);

        InitializeComponent();

        PeerNameText.Text = session.DeviceName;
        PeerAddressText.Text = address ?? string.Empty;
        CodeText.Text = session.DisplayCode;
        NameBox.Text = session.DeviceName;

        IsPrimaryButtonEnabled = false;
    }

    /// <summary>What the user wants to call this device once paired.</summary>
    public string ContactName => NameBox.Text.Trim();

    private void OnFormChanged(object sender, RoutedEventArgs e) => UpdateConfirmState();

    private void OnNameChanged(object sender, TextChangedEventArgs e) => UpdateConfirmState();

    /// <summary>
    /// Confirming needs both a name to file the device under and an explicit statement
    /// that the digits match. Neither is a formality: without the tick, the button is
    /// just something to click past.
    /// </summary>
    private void UpdateConfirmState() =>
        IsPrimaryButtonEnabled = MatchCheckBox.IsChecked == true
            && !string.IsNullOrWhiteSpace(NameBox.Text);
}
