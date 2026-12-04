using Keyward.App.Infrastructure;
using Keyward.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>Create, rename and delete folders. Changes apply immediately.</summary>
public sealed partial class FolderManagerDialog : ContentDialog
{
    public FolderManagerDialog()
    {
        ViewModel = AppHost.Resolve<FolderManagerViewModel>();
        InitializeComponent();
    }

    public FolderManagerViewModel ViewModel { get; }

    /// <summary>True when anything changed, so the caller knows to refresh its lists.</summary>
    public bool FoldersChanged { get; private set; }

    public async Task LoadAsync()
    {
        ViewModel.FoldersChanged += OnFoldersChanged;
        Closed += OnClosed;

        await ViewModel.LoadAsync(CancellationToken.None);
    }

    private void OnFoldersChanged(object? sender, EventArgs e) => FoldersChanged = true;

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        ViewModel.FoldersChanged -= OnFoldersChanged;
        Closed -= OnClosed;
    }

    private async void OnFolderNameLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FolderRow row })
        {
            await UiFailureBoundary.GuardAsync(
                "Folders.Rename",
                () => ViewModel.RenameAsync(row, CancellationToken.None));
        }
    }

    private async void OnDeleteFolderClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FolderRow row })
        {
            // No confirmation: the entries inside survive and simply lose their
            // folder, so nothing here is destructive enough to interrupt for.
            await UiFailureBoundary.GuardAsync(
                "Folders.Delete",
                () => ViewModel.DeleteAsync(row, CancellationToken.None));
        }
    }
}
