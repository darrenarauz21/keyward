using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>Lists, filters and edits the entries of the open vault.</summary>
public sealed partial class VaultViewModel : ObservableViewModel
{
    private readonly ICredentialService credentialService;
    private readonly IFolderService folderService;
    private readonly IPasswordStrengthEvaluator strengthEvaluator;
    private readonly IAppSettingsService settingsService;
    private readonly IClipboardService clipboardService;
    private readonly ILocalizationService localization;
    private readonly ITotpGenerator totpGenerator;

    private readonly List<CredentialListItem> allItems = [];

    /// <summary>Parsed second factor of the selected entry, or null when it has none.</summary>
    private TotpConfiguration? totp;

    public VaultViewModel(
        ICredentialService credentialService,
        IFolderService folderService,
        IPasswordStrengthEvaluator strengthEvaluator,
        IAppSettingsService settingsService,
        IClipboardService clipboardService,
        ILocalizationService localization,
        ITotpGenerator totpGenerator)
    {
        this.credentialService = credentialService;
        this.folderService = folderService;
        this.strengthEvaluator = strengthEvaluator;
        this.settingsService = settingsService;
        this.clipboardService = clipboardService;
        this.localization = localization;
        this.totpGenerator = totpGenerator;
    }

    /// <summary>Folder filter options, with "all folders" first.</summary>
    public ObservableCollection<FolderChoice> FolderFilters { get; } = [];

    [ObservableProperty]
    private FolderChoice? selectedFolderFilter;

    /// <summary>Reloads the folder filter, keeping the current selection where it still exists.</summary>
    public async Task LoadFoldersAsync(CancellationToken cancellationToken)
    {
        Guid? previous = SelectedFolderFilter?.Id;

        FolderFilters.Clear();
        FolderFilters.Add(FolderChoice.None(localization.GetString("Vault_AllFolders")));

        IReadOnlyList<Folder> folders = await folderService.GetAllAsync(cancellationToken);

        foreach (Folder folder in folders.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            FolderFilters.Add(new FolderChoice(folder.Id, folder.Name));
        }

        SelectedFolderFilter = FolderFilters.FirstOrDefault(choice => choice.Id == previous)
            ?? FolderFilters[0];
    }

    /// <summary>Raised when the view should open the editor for <see cref="SelectedItem"/>.</summary>
    public event EventHandler<CredentialEntry?>? EditRequested;

    public ObservableCollection<CredentialListItem> Items { get; } = [];

    [ObservableProperty]
    private CredentialListItem? selectedItem;

    [ObservableProperty]
    private string searchQuery = string.Empty;

    [ObservableProperty]
    private bool showFavoritesOnly;

    [ObservableProperty]
    private bool isPasswordRevealed;

    public bool HasEntries => allItems.Count > 0;

    public bool HasSelection => SelectedItem is not null;

    /// <summary>Custom fields of the selected entry, ready for display.</summary>
    public ObservableCollection<CustomFieldView> CustomFields { get; } = [];

    public bool HasCustomFields => CustomFields.Count > 0;

    public string RevealedPassword => IsPasswordRevealed && SelectedItem is not null
        ? SelectedItem.Entry.Secret.Password
        : new string('•', 12);

    // ---------------------------------------------------------------- second factor

    [ObservableProperty]
    private string totpCode = string.Empty;

    [ObservableProperty]
    private int totpSecondsRemaining;

    /// <summary>True only when the selected entry carries a usable seed.</summary>
    public bool HasTotp => totp is not null;

    /// <summary>
    /// Recomputes the visible code. Called once a second by the view: the code is a
    /// function of the clock, so nothing raises a change on its own.
    /// </summary>
    public void RefreshTotp()
    {
        if (totp is null)
        {
            return;
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;

        TotpCode = totpGenerator.Generate(totp, now);
        TotpSecondsRemaining = totpGenerator.SecondsRemaining(totp, now);
    }

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            await LoadFoldersAsync(cancellationToken);

            IReadOnlyList<CredentialEntry> entries = await credentialService.GetAllAsync(cancellationToken);

            allItems.Clear();
            foreach (CredentialEntry entry in entries)
            {
                allItems.Add(new CredentialListItem(entry, strengthEvaluator.Evaluate(entry.Secret.Password)));
            }

            ApplyFilter();
            OnPropertyChanged(nameof(HasEntries));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CreateEntry() => EditRequested?.Invoke(this, null);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void EditEntry()
    {
        if (SelectedItem is not null)
        {
            EditRequested?.Invoke(this, SelectedItem.Entry);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteEntryAsync(CancellationToken cancellationToken)
    {
        if (SelectedItem is null)
        {
            return;
        }

        Guid id = SelectedItem.Id;
        await credentialService.DeleteAsync(id, cancellationToken);

        allItems.RemoveAll(item => item.Id == id);
        SelectedItem = null;
        ApplyFilter();
        OnPropertyChanged(nameof(HasEntries));
        StatusMessage = localization.GetString("Vault_Status_Deleted");
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task CopyPasswordAsync(CancellationToken cancellationToken)
    {
        if (SelectedItem is null)
        {
            return;
        }

        AppSettings settings = await settingsService.LoadAsync(cancellationToken);
        clipboardService.CopySensitive(SelectedItem.Entry.Secret.Password, settings.ClipboardClearSeconds);
        StatusMessage = localization.GetString("Vault_Status_PasswordCopied", settings.ClipboardClearSeconds);
    }

    [RelayCommand(CanExecute = nameof(HasTotp))]
    private async Task CopyTotpAsync(CancellationToken cancellationToken)
    {
        if (totp is null)
        {
            return;
        }

        // The code is as sensitive as the password and expires just as fast, so it
        // takes the same path: no clipboard history, cleared on a countdown.
        AppSettings settings = await settingsService.LoadAsync(cancellationToken);
        int seconds = Math.Min(settings.ClipboardClearSeconds, TotpSecondsRemaining);

        clipboardService.CopySensitive(TotpCode, Math.Max(seconds, 1));
        StatusMessage = localization.GetString("Vault_Status_TotpCopied");
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void CopyUsername()
    {
        if (SelectedItem is null)
        {
            return;
        }

        clipboardService.CopyPlain(SelectedItem.Entry.Secret.Username);
        StatusMessage = localization.GetString("Vault_Status_UsernameCopied");
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task ToggleFavoriteAsync(CancellationToken cancellationToken)
    {
        if (SelectedItem is null)
        {
            return;
        }

        CredentialEntry entry = SelectedItem.Entry;
        entry.IsFavorite = !entry.IsFavorite;

        await credentialService.UpdateAsync(entry, cancellationToken);
        SelectedItem.Refresh();
        ApplyFilter();
    }

    /// <summary>Refreshes a single item after the editor saved it.</summary>
    public void ApplyEntryChange(CredentialEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        CredentialListItem? existing = allItems.FirstOrDefault(item => item.Id == entry.Id);

        if (existing is null)
        {
            allItems.Insert(0, new CredentialListItem(entry, strengthEvaluator.Evaluate(entry.Secret.Password)));
        }
        else
        {
            existing.Strength = strengthEvaluator.Evaluate(entry.Secret.Password);
            existing.Refresh();
        }

        ApplyFilter();
        OnPropertyChanged(nameof(HasEntries));
    }

    partial void OnSelectedFolderFilterChanged(FolderChoice? value) => ApplyFilter();

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    partial void OnShowFavoritesOnlyChanged(bool value) => ApplyFilter();

    partial void OnIsPasswordRevealedChanged(bool value)
    {
        OnPropertyChanged(nameof(RevealedPassword));

        // Fields marked as secrets follow the same reveal toggle as the password.
        RefreshCustomFields();
    }

    /// <summary>
    /// Rebuilds the displayed custom fields. A protected value is masked unless the
    /// user has revealed the entry, so a shoulder-surfer sees no more than they would
    /// of the password itself.
    /// </summary>
    private void RefreshCustomFields()
    {
        CustomFields.Clear();

        foreach (CustomField field in SelectedItem?.Entry.Secret?.CustomFields ?? [])
        {
            if (string.IsNullOrWhiteSpace(field.Name))
            {
                continue;
            }

            CustomFields.Add(new CustomFieldView(
                field.Name,
                field.IsProtected && !IsPasswordRevealed ? new string('•', 12) : field.Value));
        }

        OnPropertyChanged(nameof(HasCustomFields));
    }

    partial void OnSelectedItemChanged(CredentialListItem? value)
    {
        IsPasswordRevealed = false;
        UpdateTotpConfiguration(value);
        RefreshCustomFields();

        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(RevealedPassword));

        EditEntryCommand.NotifyCanExecuteChanged();
        DeleteEntryCommand.NotifyCanExecuteChanged();
        CopyPasswordCommand.NotifyCanExecuteChanged();
        CopyUsernameCommand.NotifyCanExecuteChanged();
        CopyTotpCommand.NotifyCanExecuteChanged();
        ToggleFavoriteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// A seed that no longer parses leaves the entry without a second factor rather
    /// than showing a code that would be rejected.
    /// </summary>
    private void UpdateTotpConfiguration(CredentialListItem? item)
    {
        totp = TotpConfiguration.TryParse(item?.Entry.Secret?.TotpSecret, out TotpConfiguration? parsed)
            ? parsed
            : null;

        TotpCode = string.Empty;
        TotpSecondsRemaining = 0;

        OnPropertyChanged(nameof(HasTotp));
        RefreshTotp();
    }

    private void ApplyFilter()
    {
        Guid? previousSelection = SelectedItem?.Id;

        Guid? folderFilter = SelectedFolderFilter?.Id;

        IEnumerable<CredentialListItem> filtered = allItems
            .Where(item => item.Matches(SearchQuery))
            .Where(item => !ShowFavoritesOnly || item.IsFavorite)
            .Where(item => folderFilter is null || item.Entry.FolderId == folderFilter)
            .OrderByDescending(item => item.IsFavorite)
            .ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase);

        Items.Clear();
        foreach (CredentialListItem item in filtered)
        {
            Items.Add(item);
        }

        if (previousSelection is { } id)
        {
            SelectedItem = Items.FirstOrDefault(item => item.Id == id);
        }
    }
}

/// <summary>A custom field as the detail pane shows it, already masked if protected.</summary>
public sealed record CustomFieldView(string Name, string DisplayValue);
