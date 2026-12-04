using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Keyward.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Keyward.App.Views;

/// <summary>Modal editor for creating and updating an entry.</summary>
public sealed partial class EntryEditorDialog : ContentDialog
{
    private bool isSyncingSelectors;

    public EntryEditorDialog()
    {
        ViewModel = AppHost.Resolve<EntryEditorViewModel>();

        InitializeComponent();

        PrimaryButtonClick += OnPrimaryButtonClick;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closed += OnClosed;
    }

    public EntryEditorViewModel ViewModel { get; }

    /// <summary>Set once the dialog has persisted the entry.</summary>
    public CredentialEntry? SavedEntry { get; private set; }

    /// <summary>Fills the form. Pass <c>null</c> to start a new entry.</summary>
    public async Task LoadAsync(CredentialEntry? entry)
    {
        await ViewModel.LoadAsync(entry, CancellationToken.None);
        PasswordField.Password = ViewModel.Password;
        SyncSelectors();
    }

    private void SyncSelectors()
    {
        isSyncingSelectors = true;

        try
        {
            KindSelector.SelectedIndex = (int)ViewModel.Kind;
            EnvironmentSelector.SelectedIndex = (int)ViewModel.SelectedEnvironment;
            FormatSelector.SelectedIndex = (int)ViewModel.KeyFormat;
            ExpirySelector.SelectedIndex = (int)ViewModel.SelectedExpiryMode;
            ExpiryDatePicker.Date = ViewModel.ExpiresOn;
        }
        finally
        {
            isSyncingSelectors = false;
        }
    }

    private void OnKindSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!isSyncingSelectors)
        {
            ViewModel.Kind = (CredentialKind)Math.Max(KindSelector.SelectedIndex, 0);
        }
    }

    private void OnEnvironmentSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!isSyncingSelectors)
        {
            ViewModel.SelectedEnvironment = (DeploymentEnvironment)Math.Max(EnvironmentSelector.SelectedIndex, 0);
        }
    }

    private void OnFormatSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!isSyncingSelectors)
        {
            ViewModel.KeyFormat = (ApiKeyFormat)Math.Max(FormatSelector.SelectedIndex, 0);
        }
    }

    private void OnExpirySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!isSyncingSelectors)
        {
            ViewModel.SelectedExpiryMode = (ExpiryMode)Math.Max(ExpirySelector.SelectedIndex, 0);
        }
    }

    private void OnExpiryDateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        if (!isSyncingSelectors)
        {
            ViewModel.ExpiresOn = args.NewDate;
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e) =>
        ViewModel.Password = PasswordField.Password;

    /// <summary>
    /// The row to remove travels on the button's DataContext: inside an ItemsControl
    /// template a command binding would resolve against the item, not the view model.
    /// </summary>
    private void OnRemoveCustomFieldClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CustomFieldRow row })
        {
            ViewModel.RemoveCustomFieldCommand.Execute(row);
        }
    }

    private void OnRevealToggled(object sender, RoutedEventArgs e) =>
        PasswordField.PasswordRevealMode = sender is ToggleButton { IsChecked: true }
            ? PasswordRevealMode.Visible
            : PasswordRevealMode.Hidden;

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // The generator writes straight to the view model; mirror the value into the control.
        if (e.PropertyName == nameof(EntryEditorViewModel.Password)
            && !string.Equals(PasswordField.Password, ViewModel.Password, StringComparison.Ordinal))
        {
            PasswordField.Password = ViewModel.Password;
        }
    }

    private async void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();

        try
        {
            string? validationError = ViewModel.Validate();

            if (validationError is not null)
            {
                ViewModel.StatusMessage = validationError;
                args.Cancel = true;
                return;
            }

            SavedEntry = await ViewModel.SaveAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            // Saving is the one place where losing the dialog would also lose what the
            // user typed, so the failure is reported in the dialog and it stays open.
            DiagnosticsLog.Record("EntryEditor.Save", exception);
            ViewModel.StatusMessage = AppHost.Resolve<ILocalizationService>()
                .GetString("App_Error_Unexpected");
            args.Cancel = true;
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        PrimaryButtonClick -= OnPrimaryButtonClick;
        Closed -= OnClosed;
        PasswordField.Password = string.Empty;
    }
}
