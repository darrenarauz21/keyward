using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>Lists deleted entries and offers the only way back from a deletion.</summary>
public sealed partial class TrashViewModel : ObservableViewModel
{
    private readonly ICredentialService credentialService;
    private readonly ILocalizationService localization;

    public TrashViewModel(ICredentialService credentialService, ILocalizationService localization)
    {
        this.credentialService = credentialService;
        this.localization = localization;
    }

    /// <summary>Raised after a restore so the vault list can pick the entry back up.</summary>
    public event EventHandler? VaultChanged;

    public ObservableCollection<TrashListItem> Items { get; } = [];

    [ObservableProperty]
    private TrashListItem? selectedItem;

    public bool HasItems => Items.Count > 0;

    public bool IsEmpty => !HasItems && !IsBusy;

    public bool HasSelection => SelectedItem is not null;

    public string RetentionSummary =>
        localization.GetString("Trash_Retention", TrashPolicy.RetentionDays);

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            // Purging here as well as on unlock keeps the promise honest for a session
            // that stays open past an entry's last day.
            await credentialService.PurgeExpiredAsync(cancellationToken);

            IReadOnlyList<DeletedCredential> deleted =
                await credentialService.GetDeletedAsync(cancellationToken);

            Items.Clear();
            foreach (DeletedCredential item in deleted)
            {
                Items.Add(new TrashListItem(item, localization));
            }

            SelectedItem = null;
            RaiseListProperties();
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task RestoreAsync(CancellationToken cancellationToken)
    {
        if (SelectedItem is null)
        {
            return;
        }

        string title = SelectedItem.Title;

        await credentialService.RestoreAsync(SelectedItem.Id, cancellationToken);

        Items.Remove(SelectedItem);
        SelectedItem = null;
        RaiseListProperties();

        StatusMessage = localization.GetString("Trash_Status_Restored", title);
        VaultChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Erases the selected entry. The view confirms first: past this point the
    /// encrypted payload is gone and no backup inside the application holds it.
    /// </summary>
    public async Task DeletePermanentlyAsync(CancellationToken cancellationToken)
    {
        if (SelectedItem is null)
        {
            return;
        }

        string title = SelectedItem.Title;

        await credentialService.DeletePermanentlyAsync(SelectedItem.Id, cancellationToken);

        Items.Remove(SelectedItem);
        SelectedItem = null;
        RaiseListProperties();

        StatusMessage = localization.GetString("Trash_Status_Erased", title);
    }

    /// <summary>Erases everything in the trash. The view confirms first.</summary>
    public async Task EmptyAsync(CancellationToken cancellationToken)
    {
        int erased = await credentialService.EmptyTrashAsync(cancellationToken);

        Items.Clear();
        SelectedItem = null;
        RaiseListProperties();

        StatusMessage = localization.GetString("Trash_Status_Emptied", erased);
    }

    partial void OnSelectedItemChanged(TrashListItem? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        RestoreCommand.NotifyCanExecuteChanged();
    }

    private void RaiseListProperties()
    {
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
    }
}

/// <summary>Presentation wrapper around a deleted entry.</summary>
public sealed class TrashListItem
{
    private readonly DeletedCredential deleted;

    public TrashListItem(DeletedCredential deleted, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(deleted);
        ArgumentNullException.ThrowIfNull(localization);

        this.deleted = deleted;

        Countdown = deleted.DaysRemaining == 0
            ? localization.GetString("Trash_LastDay")
            : localization.GetString("Trash_DaysRemaining", deleted.DaysRemaining);
    }

    public Guid Id => deleted.Entry.Id;

    public string Title => string.IsNullOrWhiteSpace(deleted.Entry.Secret.Title)
        ? deleted.Entry.Secret.Username
        : deleted.Entry.Secret.Title;

    public string Username => deleted.Entry.Secret.Username;

    public DateTimeOffset DeletedAt => deleted.DeletedAt.ToLocalTime();

    /// <summary>How long is left before this entry is erased, already worded for display.</summary>
    public string Countdown { get; }

    /// <summary>Drives the warning colour on the last few days.</summary>
    public bool IsExpiringSoon => deleted.DaysRemaining <= 3;
}
