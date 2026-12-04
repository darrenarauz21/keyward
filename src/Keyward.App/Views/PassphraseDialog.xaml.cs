using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>
/// Asks for the passphrase that seals or opens an archive. Confirmation is only
/// requested when a new archive is being created.
/// </summary>
public sealed partial class PassphraseDialog : ContentDialog
{
    private const int MinimumLength = 12;

    private readonly ILocalizationService localization;
    private readonly bool requiresConfirmation;

    public PassphraseDialog(string explanationKey, bool requiresConfirmation)
    {
        localization = AppHost.Resolve<ILocalizationService>();
        this.requiresConfirmation = requiresConfirmation;

        InitializeComponent();

        Title = localization.GetString(
            requiresConfirmation ? "Backup_ExportTitle" : "Backup_ImportTitle");
        ExplanationText.Text = localization.GetString(explanationKey);
        ConfirmBox.Visibility = requiresConfirmation ? Visibility.Visible : Visibility.Collapsed;

        PrimaryButtonClick += OnPrimaryButtonClick;
        Closed += OnClosed;
    }

    /// <summary>The passphrase the user typed. Cleared when the dialog closes.</summary>
    public string Passphrase { get; private set; } = string.Empty;

    private void OnPassphraseChanged(object sender, RoutedEventArgs e) => ErrorBar.IsOpen = false;

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        string value = PassphraseBox.Password;

        if (value.Length < MinimumLength)
        {
            Reject("Backup_Error_TooShort", args);
            return;
        }

        if (requiresConfirmation && !string.Equals(value, ConfirmBox.Password, StringComparison.Ordinal))
        {
            Reject("Backup_Error_Mismatch", args);
            return;
        }

        Passphrase = value;
    }

    private void Reject(string messageKey, ContentDialogButtonClickEventArgs args)
    {
        ErrorBar.Message = localization.GetString(messageKey);
        ErrorBar.IsOpen = true;
        args.Cancel = true;
    }

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        PassphraseBox.Password = string.Empty;
        ConfirmBox.Password = string.Empty;
        PrimaryButtonClick -= OnPrimaryButtonClick;
        Closed -= OnClosed;
    }
}
