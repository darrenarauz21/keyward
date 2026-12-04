using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>Applies encryption around the contact repository.</summary>
public sealed class ContactService : IContactService
{
    private const string Scope = "contact";

    private readonly IContactRepository repository;
    private readonly PayloadSerializer serializer;
    private readonly IClock clock;

    public ContactService(
        IContactRepository repository,
        IPayloadProtector protector,
        IVaultSession session,
        IClock clock)
    {
        this.repository = repository;
        this.clock = clock;
        serializer = new PayloadSerializer(protector, session);
    }

    public async Task<IReadOnlyList<Contact>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ContactRecord> records = await repository.GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        var contacts = new List<Contact>(records.Count);
        foreach (ContactRecord record in records)
        {
            contacts.Add(Map(record));
        }

        return contacts;
    }

    public async Task<Contact?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        ContactRecord? record = await repository.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return record is null ? null : Map(record);
    }

    public async Task<Contact> AddAsync(
        string name,
        IdentityPublicKeys publicKeys,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(publicKeys);

        DateTimeOffset now = clock.UtcNow;
        var contact = new Contact
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            PublicKeys = publicKeys,

            // Deliberately unverified. Trusting a contact the moment their keys arrive
            // is precisely the gap the fingerprint comparison exists to close.
            VerifiedAt = null,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await repository.InsertAsync(ToRecord(contact), cancellationToken).ConfigureAwait(false);
        return contact;
    }

    public async Task RenameAsync(Guid id, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Contact contact = await RequireAsync(id, cancellationToken).ConfigureAwait(false);

        contact.Name = name.Trim();
        contact.UpdatedAt = clock.UtcNow;

        await repository.UpdateAsync(ToRecord(contact), cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkVerifiedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Contact contact = await RequireAsync(id, cancellationToken).ConfigureAwait(false);

        contact.VerifiedAt = clock.UtcNow;
        contact.UpdatedAt = contact.VerifiedAt.Value;

        await repository.UpdateAsync(ToRecord(contact), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetDeviceAsync(
        Guid id,
        string deviceName,
        DateTimeOffset pairedAt,
        CancellationToken cancellationToken = default)
    {
        Contact contact = await RequireAsync(id, cancellationToken).ConfigureAwait(false);

        contact.DeviceName = deviceName?.Trim() ?? string.Empty;
        contact.PairedAt = pairedAt;
        contact.UpdatedAt = clock.UtcNow;

        await repository.UpdateAsync(ToRecord(contact), cancellationToken).ConfigureAwait(false);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.DeleteAsync(id, cancellationToken);

    private async Task<Contact> RequireAsync(Guid id, CancellationToken cancellationToken) =>
        await GetAsync(id, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"Contact {id} no longer exists.");

    private Contact Map(ContactRecord record)
    {
        ContactPayload payload = serializer.Open(
            record.Payload,
            VaultJsonContext.Default.ContactPayload,
            PayloadSerializer.AssociatedDataFor(Scope, record.Id));

        var publicKeys = new IdentityPublicKeys
        {
            SigningKey = payload.SigningKey,
            AgreementKey = payload.AgreementKey,
        };

        return new Contact
        {
            Id = record.Id,
            Name = payload.Name,
            PublicKeys = publicKeys,
            DeviceName = payload.DeviceName,
            PairedAt = payload.PairedAt,
            VerifiedAt = record.VerifiedAt,
            CreatedAt = record.CreatedAt,
            UpdatedAt = record.UpdatedAt,

            // Filled in here so callers can match a contact to a beacon without
            // reaching into the cryptography themselves.
            Fingerprint = ShareCryptography.Fingerprint(publicKeys),
        };
    }

    private ContactRecord ToRecord(Contact contact)
    {
        byte[] payload = serializer.Seal(
            new ContactPayload
            {
                Name = contact.Name,
                SigningKey = contact.PublicKeys.SigningKey,
                AgreementKey = contact.PublicKeys.AgreementKey,
                DeviceName = contact.DeviceName,
                PairedAt = contact.PairedAt,
            },
            VaultJsonContext.Default.ContactPayload,
            PayloadSerializer.AssociatedDataFor(Scope, contact.Id));

        return new ContactRecord(
            contact.Id,
            payload,
            contact.VerifiedAt,
            contact.CreatedAt,
            contact.UpdatedAt);
    }
}
