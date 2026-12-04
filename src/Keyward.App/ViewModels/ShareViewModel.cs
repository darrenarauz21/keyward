using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>
/// Sharing entries with colleagues: this vault's identity, the people it knows, and
/// the record of what has crossed between them.
/// </summary>
public sealed partial class ShareViewModel : ObservableViewModel
{
    private readonly IIdentityService identityService;
    private readonly IContactService contactService;
    private readonly IShareService shareService;
    private readonly ICredentialService credentialService;
    private readonly ILocalizationService localization;

    public ShareViewModel(
        IIdentityService identityService,
        IContactService contactService,
        IShareService shareService,
        ICredentialService credentialService,
        ILocalizationService localization)
    {
        this.identityService = identityService;
        this.contactService = contactService;
        this.shareService = shareService;
        this.credentialService = credentialService;
        this.localization = localization;
    }

    public ObservableCollection<ContactListItem> Contacts { get; } = [];

    public ObservableCollection<ShareHistoryItem> History { get; } = [];

    [ObservableProperty]
    private ContactListItem? selectedContact;

    [ObservableProperty]
    private string myFingerprint = string.Empty;

    public bool HasContacts => Contacts.Count > 0;

    public bool HasHistory => History.Count > 0;

    public bool HasSelection => SelectedContact is not null;

    /// <summary>Only a verified contact should be handed a secret without a second thought.</summary>
    public bool CanVerifySelection => SelectedContact is { IsVerified: false };

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            // This identity's own digits, for recognising it. Verifying a contact uses
            // a different, pairwise number, which the verification dialog shows.
            MyFingerprint = await identityService.GetOwnFingerprintAsync(cancellationToken);

            await ReloadContactsAsync(cancellationToken);
            await ReloadHistoryAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ReloadContactsAsync(CancellationToken cancellationToken)
    {
        Guid? previous = SelectedContact?.Id;

        IReadOnlyList<Contact> contacts = await contactService.GetAllAsync(cancellationToken);

        Contacts.Clear();
        foreach (Contact contact in contacts.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Contacts.Add(new ContactListItem(contact, localization));
        }

        SelectedContact = Contacts.FirstOrDefault(item => item.Id == previous);
        OnPropertyChanged(nameof(HasContacts));
    }

    public async Task ReloadHistoryAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SharedCredential> shared = await shareService.GetHistoryAsync(cancellationToken);

        History.Clear();
        foreach (SharedCredential item in shared)
        {
            History.Add(new ShareHistoryItem(item, localization));
        }

        OnPropertyChanged(nameof(HasHistory));
    }

    /// <summary>Entries available to send, newest first.</summary>
    public async Task<IReadOnlyList<CredentialEntry>> GetSendableEntriesAsync(
        CancellationToken cancellationToken) =>
        await credentialService.GetAllAsync(cancellationToken);

    public Task ExportCardAsync(string path, string label, CancellationToken cancellationToken) =>
        identityService.ExportCardAsync(path, label, cancellationToken);

    public Task<IdentityCard> ReadCardAsync(string path, CancellationToken cancellationToken) =>
        identityService.ReadCardAsync(path, cancellationToken);

    public async Task AddContactAsync(
        string name,
        IdentityPublicKeys publicKeys,
        CancellationToken cancellationToken)
    {
        Contact contact = await contactService.AddAsync(name, publicKeys, cancellationToken);

        await ReloadContactsAsync(cancellationToken);
        SelectedContact = Contacts.FirstOrDefault(item => item.Id == contact.Id);

        StatusMessage = localization.GetString("Share_Status_ContactAdded", contact.Name);
    }

    public async Task<string> GetPairFingerprintAsync(Guid contactId, CancellationToken cancellationToken)
    {
        Contact contact = await contactService.GetAsync(contactId, cancellationToken)
            ?? throw new InvalidOperationException($"Contact {contactId} no longer exists.");

        return await identityService.GetPairFingerprintAsync(contact, cancellationToken);
    }

    public async Task MarkVerifiedAsync(Guid contactId, CancellationToken cancellationToken)
    {
        await contactService.MarkVerifiedAsync(contactId, cancellationToken);
        await ReloadContactsAsync(cancellationToken);

        StatusMessage = localization.GetString("Share_Status_Verified");
    }

    public async Task DeleteContactAsync(Guid contactId, CancellationToken cancellationToken)
    {
        await contactService.DeleteAsync(contactId, cancellationToken);

        await ReloadContactsAsync(cancellationToken);

        // The history survives on purpose, so what they hold is still answerable.
        await ReloadHistoryAsync(cancellationToken);

        StatusMessage = localization.GetString("Share_Status_ContactDeleted");
    }

    public async Task SendAsync(
        string path,
        Guid contactId,
        IReadOnlyList<Guid> entryIds,
        CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            await shareService.ExportAsync(path, contactId, entryIds, cancellationToken);
            await ReloadHistoryAsync(cancellationToken);

            StatusMessage = localization.GetString("Share_Status_Sent", entryIds.Count);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task<ShareFilePreview> InspectAsync(string path, CancellationToken cancellationToken) =>
        shareService.InspectAsync(path, cancellationToken);

    public async Task<int> ReceiveAsync(string path, CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            int imported = await shareService.ImportAsync(path, cancellationToken);

            await ReloadHistoryAsync(cancellationToken);
            StatusMessage = localization.GetString("Share_Status_Received", imported);

            return imported;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Throws the identity away and starts a new one. Every contact drops back to
    /// unverified, which is deliberate and why the view confirms first.
    /// </summary>
    public async Task RotateIdentityAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            await identityService.RotateAsync(cancellationToken);
            await LoadAsync(cancellationToken);

            StatusMessage = localization.GetString("Share_Status_Rotated");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>What was ever sent to a contact: the list to rotate when they leave.</summary>
    public async Task<IReadOnlyList<ShareHistoryItem>> GetRotationListAsync(
        Guid contactId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<SharedCredential> shared = await shareService.GetSharedWithAsync(
            contactId,
            cancellationToken);

        return [.. shared
            .Where(item => item.Direction == ShareDirection.Sent)
            .Select(item => new ShareHistoryItem(item, localization))];
    }

    partial void OnSelectedContactChanged(ContactListItem? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanVerifySelection));
    }
}

/// <summary>A contact as the list shows them.</summary>
public sealed class ContactListItem
{
    private readonly Contact contact;

    public ContactListItem(Contact contact, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(localization);

        this.contact = contact;

        Status = contact.IsVerified
            ? localization.GetString("Share_Contact_Verified")
            : localization.GetString("Share_Contact_Unverified");
    }

    public Guid Id => contact.Id;

    public string Name => contact.Name;

    public bool IsVerified => contact.IsVerified;

    /// <summary>Worded status, so the list never relies on colour alone.</summary>
    public string Status { get; }
}

/// <summary>One entry crossing between this vault and someone else.</summary>
public sealed class ShareHistoryItem
{
    private readonly SharedCredential shared;

    public ShareHistoryItem(SharedCredential shared, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(localization);

        this.shared = shared;

        Direction = localization.GetString(
            shared.Direction == ShareDirection.Sent ? "Share_Direction_Sent" : "Share_Direction_Received");

        // A deleted contact still counts: losing the name must not lose the record.
        ContactName = shared.Contact?.Name ?? localization.GetString("Share_Contact_Removed");
    }

    public string Title => string.IsNullOrWhiteSpace(shared.Entry.Secret.Title)
        ? shared.Entry.Secret.Username
        : shared.Entry.Secret.Title;

    public string ContactName { get; }

    public string Direction { get; }

    public DateTimeOffset OccurredAt => shared.OccurredAt.ToLocalTime();
}

/// <summary>An entry offered in the send dialog.</summary>
public sealed class SendableEntry(CredentialEntry entry)
{
    private readonly CredentialEntry entry = entry;

    public Guid Id => entry.Id;

    public string Title => string.IsNullOrWhiteSpace(entry.Secret.Title)
        ? entry.Secret.Username
        : entry.Secret.Title;

    /// <summary>Username, or the address when there is no username to show.</summary>
    public string Subtitle => string.IsNullOrWhiteSpace(entry.Secret.Username)
        ? entry.Secret.Url
        : entry.Secret.Username;
}
