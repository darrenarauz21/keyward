using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>
/// Comparing a pair fingerprint out of band. This is the step that turns encryption
/// into protection: without it, a key swapped in transit goes unnoticed and the
/// message is sealed to whoever did the swapping.
/// </summary>
public sealed partial class ContactVerificationDialog : ContentDialog
{
    public ContactVerificationDialog(string contactName, string fingerprint)
    {
        InitializeComponent();

        Title = $"{Title} — {contactName}";
        FingerprintText.Text = fingerprint;

        // Confirming stays out of reach until the user ticks the box saying they
        // actually compared the digits somewhere other than here.
        IsPrimaryButtonEnabled = false;
    }

    private void OnConfirmationChanged(object sender, RoutedEventArgs e) =>
        IsPrimaryButtonEnabled = ConfirmCheckBox.IsChecked == true;
}
