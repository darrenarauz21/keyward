using Keyward.App.ViewModels;
using Keyward.Core.Models;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>Picking what goes to whom, before the file is written.</summary>
public sealed partial class ShareSendDialog : ContentDialog
{
    public ShareSendDialog(ContactListItem recipient, IReadOnlyList<CredentialEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(entries);

        InitializeComponent();

        RecipientText.Text = recipient.Name;
        UnverifiedBar.IsOpen = !recipient.IsVerified;

        EntriesList.ItemsSource = entries.Select(entry => new SendableEntry(entry)).ToList();

        // Nothing selected yet, so there is nothing to send yet.
        IsPrimaryButtonEnabled = false;
    }

    /// <summary>Entries the user ticked, in the order the list shows them.</summary>
    public IReadOnlyList<Guid> SelectedIds =>
        [.. EntriesList.SelectedItems.OfType<SendableEntry>().Select(entry => entry.Id)];

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        IsPrimaryButtonEnabled = EntriesList.SelectedItems.Count > 0;
}
