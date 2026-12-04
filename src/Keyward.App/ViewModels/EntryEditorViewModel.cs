using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;
using Keyward.Core.Validation;

namespace Keyward.App.ViewModels;

/// <summary>Backs the create/edit dialog for a single entry.</summary>
public sealed partial class EntryEditorViewModel : ObservableViewModel
{
    private readonly ICredentialService credentialService;
    private readonly IFolderService folderService;
    private readonly IPasswordGenerator passwordGenerator;
    private readonly IApiKeyGenerator apiKeyGenerator;
    private readonly IPasswordStrengthEvaluator strengthEvaluator;
    private readonly IAppSettingsService settingsService;
    private readonly ILocalizationService localization;

    private CredentialEntry? existingEntry;

    public EntryEditorViewModel(
        ICredentialService credentialService,
        IFolderService folderService,
        IPasswordGenerator passwordGenerator,
        IApiKeyGenerator apiKeyGenerator,
        IPasswordStrengthEvaluator strengthEvaluator,
        IAppSettingsService settingsService,
        ILocalizationService localization)
    {
        this.credentialService = credentialService;
        this.folderService = folderService;
        this.passwordGenerator = passwordGenerator;
        this.apiKeyGenerator = apiKeyGenerator;
        this.strengthEvaluator = strengthEvaluator;
        this.settingsService = settingsService;
        this.localization = localization;
    }

    /// <summary>Folders offered by the picker, with "no folder" first.</summary>
    public ObservableCollection<FolderChoice> Folders { get; } = [];

    /// <summary>
    /// User defined key/value pairs. These have been stored and read since the first
    /// release; this is the first version that lets anyone edit them.
    /// </summary>
    public ObservableCollection<CustomFieldRow> CustomFields { get; } = [];

    [ObservableProperty]
    private FolderChoice? selectedFolder;

    public bool HasCustomFields => CustomFields.Count > 0;

    [ObservableProperty]
    private CredentialKind kind = CredentialKind.Login;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string username = string.Empty;

    [ObservableProperty]
    private string password = string.Empty;

    [ObservableProperty]
    private string url = string.Empty;

    [ObservableProperty]
    private string notes = string.Empty;

    /// <summary>Base32 seed or the whole otpauth:// URI. Empty means no second factor.</summary>
    [ObservableProperty]
    private string totpSecret = string.Empty;

    [ObservableProperty]
    private PasswordStrengthResult strength = PasswordStrengthResult.Empty;

    [ObservableProperty]
    private bool isPasswordRevealed;

    // ------------------------------------------------------------- API key fields

    [ObservableProperty]
    private DeploymentEnvironment selectedEnvironment = DeploymentEnvironment.Unspecified;

    [ObservableProperty]
    private string scopes = string.Empty;

    [ObservableProperty]
    private string keyPrefix = string.Empty;

    [ObservableProperty]
    private ApiKeyFormat keyFormat = ApiKeyFormat.Base64Url;

    // -------------------------------------------------------------------- expiry

    [ObservableProperty]
    private ExpiryMode selectedExpiryMode = ExpiryMode.Inherit;

    [ObservableProperty]
    private DateTimeOffset? expiresOn;

    public bool IsApiKey => Kind == CredentialKind.ApiKey;

    public bool IsSecureNote => Kind == CredentialKind.SecureNote;

    /// <summary>Notes carry no credential, so the secret block is hidden for them.</summary>
    public bool HasSecret => Kind != CredentialKind.SecureNote;

    /// <summary>The strength meter only means something for a human password.</summary>
    public bool ShowsStrength => Kind == CredentialKind.Login;

    public bool IsExpiryDateVisible => SelectedExpiryMode == ExpiryMode.ExpiresOn;

    public bool IsEditing => existingEntry is not null;

    public bool HasRotationHistory => RotationCount > 0;

    // A payload written by an older version can come back without this collection,
    // and this runs from a binding before anything else has touched the entry.
    public int RotationCount => existingEntry?.Secret?.RotationHistory?.Count ?? 0;

    public string RotationSummary => localization.GetString("Editor_RotationCount", RotationCount);

    public string HeaderText => localization.GetString(IsEditing ? "Editor_Title_Edit" : "Editor_Title_New");

    public string SecretLabel => localization.GetString(IsApiKey ? "Field_ApiKey" : "Field_Password");

    /// <summary>
    /// Prepares the form. Pass <c>null</c> to create a new entry. Async because the
    /// folder list has to be decrypted before the picker can show anything.
    /// </summary>
    public async Task LoadAsync(CredentialEntry? entry, CancellationToken cancellationToken = default)
    {
        Load(entry);
        await LoadFoldersAsync(entry?.FolderId, cancellationToken);
    }

    private async Task LoadFoldersAsync(Guid? selectedId, CancellationToken cancellationToken)
    {
        Folders.Clear();
        Folders.Add(FolderChoice.None(localization.GetString("Editor_Folder_None")));

        try
        {
            IReadOnlyList<Folder> folders = await folderService.GetAllAsync(cancellationToken);

            foreach (Folder folder in folders.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Folders.Add(new FolderChoice(folder.Id, folder.Name));
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or VaultLockedException)
        {
            // An entry is still perfectly editable without its folder list.
            DiagnosticsLog.Record("EntryEditor.Folders", exception);
        }

        SelectedFolder = Folders.FirstOrDefault(choice => choice.Id == selectedId) ?? Folders[0];
    }

    /// <summary>Prepares the form. Pass <c>null</c> to create a new entry.</summary>
    public void Load(CredentialEntry? entry)
    {
        existingEntry = entry;

        CredentialSecret? secret = entry?.Secret;

        CustomFields.Clear();
        foreach (CustomField field in secret?.CustomFields ?? [])
        {
            CustomFields.Add(new CustomFieldRow(field.Name, field.Value, field.IsProtected));
        }

        Kind = secret?.Kind ?? CredentialKind.Login;
        Title = secret?.Title ?? string.Empty;
        Username = secret?.Username ?? string.Empty;
        Password = secret?.Password ?? string.Empty;
        Url = secret?.Url ?? string.Empty;
        Notes = secret?.Notes ?? string.Empty;
        TotpSecret = secret?.TotpSecret ?? string.Empty;
        SelectedEnvironment = secret?.Environment ?? DeploymentEnvironment.Unspecified;
        Scopes = secret?.Scopes ?? string.Empty;
        SelectedExpiryMode = secret?.Expiry.Mode ?? ExpiryMode.Inherit;
        ExpiresOn = secret?.Expiry.ExpiresOn;
        IsPasswordRevealed = false;

        RaiseFormProperties();
    }

    [RelayCommand]
    private void AddCustomField()
    {
        CustomFields.Add(new CustomFieldRow(string.Empty, string.Empty, isProtected: false));
        OnPropertyChanged(nameof(HasCustomFields));
    }

    [RelayCommand]
    private void RemoveCustomField(CustomFieldRow? row)
    {
        if (row is not null)
        {
            CustomFields.Remove(row);
            OnPropertyChanged(nameof(HasCustomFields));
        }
    }

    /// <summary>Validates the form. Returns <c>null</c> when the input is acceptable.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            return localization.GetString("Editor_Error_TitleRequired");
        }

        if (Title.Length > 200
            || Username.Length > 200
            || Url.Length > AddressValidator.MaximumLength
            || Scopes.Length > 2000
            || Notes.Length > 20_000)
        {
            return localization.GetString("Editor_Error_TooLong");
        }

        // Bare hosts, IPs and ports are all legitimate here, so this is not a URL check.
        if (!AddressValidator.IsValid(Url))
        {
            return localization.GetString("Editor_Error_InvalidUrl");
        }

        if (SelectedExpiryMode == ExpiryMode.ExpiresOn && ExpiresOn is null)
        {
            return localization.GetString("Editor_Error_ExpiryDateRequired");
        }

        // The second factor is optional, but a seed that cannot be parsed would show a
        // code the service rejects, which is worse than having none.
        if (!string.IsNullOrWhiteSpace(TotpSecret)
            && !TotpConfiguration.TryParse(TotpSecret, out _))
        {
            return localization.GetString("Editor_Error_InvalidTotp");
        }

        // A field with a value but no name would be saved and then be impossible to
        // identify, so it is rejected rather than quietly dropped.
        foreach (CustomFieldRow row in CustomFields)
        {
            if (string.IsNullOrWhiteSpace(row.Name) && !string.IsNullOrEmpty(row.Value))
            {
                return localization.GetString("Editor_Error_CustomFieldName");
            }

            if (row.Name.Length > 100 || row.Value.Length > 5000)
            {
                return localization.GetString("Editor_Error_TooLong");
            }
        }

        return null;
    }

    /// <summary>Persists the form and returns the saved entry.</summary>
    public async Task<CredentialEntry> SaveAsync(CancellationToken cancellationToken)
    {
        CredentialSecret secret = existingEntry?.Secret ?? new CredentialSecret();

        secret.Kind = Kind;
        secret.Title = Title.Trim();
        secret.Username = Username.Trim();
        secret.Password = Password;
        secret.Url = Url.Trim();
        secret.Notes = Notes;
        secret.TotpSecret = TotpSecret.Trim();
        secret.Environment = IsApiKey ? SelectedEnvironment : DeploymentEnvironment.Unspecified;
        secret.Scopes = IsApiKey ? Scopes.Trim() : string.Empty;

        secret.Expiry = new ExpiryPolicy
        {
            Mode = SelectedExpiryMode,
            ExpiresOn = SelectedExpiryMode == ExpiryMode.ExpiresOn ? ExpiresOn : null,
            NoticeDays = secret.Expiry.NoticeDays,
        };

        // A row left completely blank is the user adding one and changing their mind,
        // not data worth persisting.
        secret.CustomFields = CustomFields
            .Where(row => !string.IsNullOrWhiteSpace(row.Name))
            .Select(row => new CustomField
            {
                Name = row.Name.Trim(),
                Value = row.Value,
                IsProtected = row.IsProtected,
            })
            .ToList();

        Guid? folderId = SelectedFolder?.Id;

        if (existingEntry is null)
        {
            secret.IssuedAt ??= DateTimeOffset.UtcNow;
            return await credentialService.CreateAsync(secret, folderId, cancellationToken);
        }

        existingEntry.Secret = secret;
        existingEntry.FolderId = folderId;
        await credentialService.UpdateAsync(existingEntry, cancellationToken);
        return existingEntry;
    }

    [RelayCommand]
    private async Task GenerateSecretAsync(CancellationToken cancellationToken)
    {
        if (IsApiKey)
        {
            Password = apiKeyGenerator.Generate(new ApiKeyGeneratorOptions
            {
                Prefix = KeyPrefix,
                Format = KeyFormat,
            });
        }
        else
        {
            AppSettings settings = await settingsService.LoadAsync(cancellationToken);
            Password = passwordGenerator.Generate(settings.GeneratorDefaults);
        }

        IsPasswordRevealed = true;
    }

    /// <summary>
    /// Replaces the secret and archives the outgoing one with its retirement date.
    /// Only available on a saved entry: there is nothing to retire otherwise.
    /// </summary>
    [RelayCommand]
    private async Task RotateSecretAsync(CancellationToken cancellationToken)
    {
        if (existingEntry is null)
        {
            return;
        }

        IsBusy = true;

        try
        {
            string replacement = IsApiKey
                ? apiKeyGenerator.Generate(new ApiKeyGeneratorOptions
                {
                    Prefix = KeyPrefix,
                    Format = KeyFormat,
                })
                : passwordGenerator.Generate(
                    (await settingsService.LoadAsync(cancellationToken)).GeneratorDefaults);

            existingEntry = await credentialService.RotateSecretAsync(
                existingEntry.Id,
                replacement,
                localization.GetString("Editor_Rotation_Reason"),
                cancellationToken);

            Password = existingEntry.Secret?.Password ?? string.Empty;
            IsPasswordRevealed = true;

            StatusMessage = localization.GetString("Editor_Status_Rotated");
            OnPropertyChanged(nameof(HasRotationHistory));
            OnPropertyChanged(nameof(RotationCount));
            OnPropertyChanged(nameof(RotationSummary));
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnPasswordChanged(string value) => Strength = strengthEvaluator.Evaluate(value);

    partial void OnKindChanged(CredentialKind value) => RaiseFormProperties();

    partial void OnSelectedExpiryModeChanged(ExpiryMode value) =>
        OnPropertyChanged(nameof(IsExpiryDateVisible));

    private void RaiseFormProperties()
    {
        OnPropertyChanged(nameof(IsApiKey));
        OnPropertyChanged(nameof(IsSecureNote));
        OnPropertyChanged(nameof(HasSecret));
        OnPropertyChanged(nameof(ShowsStrength));
        OnPropertyChanged(nameof(IsExpiryDateVisible));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(HasRotationHistory));
        OnPropertyChanged(nameof(RotationCount));
        OnPropertyChanged(nameof(RotationSummary));
        OnPropertyChanged(nameof(HeaderText));
        OnPropertyChanged(nameof(SecretLabel));
    }
}

/// <summary>An option in the folder picker. Id is null for "no folder".</summary>
public sealed record FolderChoice(Guid? Id, string Name)
{
    internal static FolderChoice None(string label) => new(null, label);

    /// <summary>The picker binds to this, so it has to be the display text.</summary>
    public override string ToString() => Name;
}

/// <summary>
/// One editable custom field. Separate from <see cref="CustomField"/> so edits stay
/// in the form until the user saves, rather than mutating the entry in place.
/// </summary>
public sealed partial class CustomFieldRow : ObservableObject
{
    public CustomFieldRow(string name, string value, bool isProtected)
    {
        this.name = name;
        this.value = value;
        this.isProtected = isProtected;
    }

    [ObservableProperty]
    private string name;

    [ObservableProperty]
    private string value;

    /// <summary>Masks the value in the form, the way the password field is masked.</summary>
    [ObservableProperty]
    private bool isProtected;
}
