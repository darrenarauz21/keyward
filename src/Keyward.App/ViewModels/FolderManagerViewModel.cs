using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>
/// Creating, renaming and deleting folders. Changes apply as they are made rather
/// than on a Save button: there is no draft state worth the extra failure mode, and
/// deleting a folder never touches the entries inside it.
/// </summary>
public sealed partial class FolderManagerViewModel : ObservableViewModel
{
    private readonly IFolderService folderService;
    private readonly ILocalizationService localization;

    public FolderManagerViewModel(IFolderService folderService, ILocalizationService localization)
    {
        this.folderService = folderService;
        this.localization = localization;
    }

    /// <summary>Raised whenever a folder was created, renamed or deleted.</summary>
    public event EventHandler? FoldersChanged;

    public ObservableCollection<FolderRow> Folders { get; } = [];

    [ObservableProperty]
    private string newFolderName = string.Empty;

    public bool HasFolders => Folders.Count > 0;

    public bool CanCreate => !string.IsNullOrWhiteSpace(NewFolderName);

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            IReadOnlyList<Folder> folders = await folderService.GetAllAsync(cancellationToken);

            Folders.Clear();
            foreach (Folder folder in folders.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Folders.Add(new FolderRow(folder));
            }

            OnPropertyChanged(nameof(HasFolders));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync(CancellationToken cancellationToken)
    {
        string name = NewFolderName.Trim();

        if (name.Length == 0)
        {
            return;
        }

        if (name.Length > 60)
        {
            StatusMessage = localization.GetString("Folders_Error_TooLong");
            return;
        }

        Folder folder = await folderService.CreateAsync(name, string.Empty, cancellationToken);

        Folders.Add(new FolderRow(folder));
        NewFolderName = string.Empty;

        OnPropertyChanged(nameof(HasFolders));
        StatusMessage = localization.GetString("Folders_Status_Created", folder.Name);
        FoldersChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Applies a rename once the user leaves the field. No-ops when nothing changed.</summary>
    public async Task RenameAsync(FolderRow? row, CancellationToken cancellationToken)
    {
        if (row is null)
        {
            return;
        }

        string name = row.Name.Trim();

        if (name.Length == 0 || name.Length > 60 || string.Equals(name, row.PersistedName, StringComparison.Ordinal))
        {
            // Put the field back the way it was rather than persisting something
            // unusable or writing for no reason.
            row.Name = row.PersistedName;
            return;
        }

        row.Folder.Name = name;
        await folderService.UpdateAsync(row.Folder, cancellationToken);

        row.Commit(name);
        StatusMessage = localization.GetString("Folders_Status_Renamed", name);
        FoldersChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Deletes a folder. The entries inside it are not deleted: the schema clears
    /// their folder reference, so they simply go back to having no folder.
    /// </summary>
    public async Task DeleteAsync(FolderRow? row, CancellationToken cancellationToken)
    {
        if (row is null)
        {
            return;
        }

        await folderService.DeleteAsync(row.Folder.Id, cancellationToken);

        Folders.Remove(row);
        OnPropertyChanged(nameof(HasFolders));

        StatusMessage = localization.GetString("Folders_Status_Deleted", row.PersistedName);
        FoldersChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnNewFolderNameChanged(string value)
    {
        OnPropertyChanged(nameof(CanCreate));
        CreateCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>One folder in the manager, with the name as last persisted.</summary>
public sealed partial class FolderRow : ObservableObject
{
    public FolderRow(Folder folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        Folder = folder;
        name = folder.Name;
        PersistedName = folder.Name;
    }

    public Folder Folder { get; }

    /// <summary>What is actually stored, used to tell a real rename from a stray focus change.</summary>
    public string PersistedName { get; private set; }

    [ObservableProperty]
    private string name;

    internal void Commit(string persisted) => PersistedName = persisted;
}
