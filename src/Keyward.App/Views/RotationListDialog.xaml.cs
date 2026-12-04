using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>
/// What a given contact was ever sent. This is the answer to "they left the team,
/// what do I have to change now?", which is why the record outlives the contact.
/// </summary>
public sealed partial class RotationListDialog : ContentDialog
{
    public RotationListDialog(string contactName, IReadOnlyList<ShareHistoryItem> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        InitializeComponent();

        Title = AppHost.Resolve<ILocalizationService>()
            .GetString("Share_Rotation_Title", contactName);

        EntriesList.ItemsSource = entries;
        EntriesList.Visibility = entries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Visibility = entries.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
