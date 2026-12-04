using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>Applies encryption around the folder repository.</summary>
public sealed class FolderService : IFolderService
{
    private const string Scope = "folder";

    private readonly IFolderRepository repository;
    private readonly PayloadSerializer serializer;
    private readonly IClock clock;

    public FolderService(
        IFolderRepository repository,
        IPayloadProtector protector,
        IVaultSession session,
        IClock clock)
    {
        this.repository = repository;
        this.clock = clock;
        serializer = new PayloadSerializer(protector, session);
    }

    public async Task<IReadOnlyList<Folder>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<FolderRecord> records = await repository.GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        var folders = new List<Folder>(records.Count);
        foreach (FolderRecord record in records)
        {
            FolderPayload payload = serializer.Open(
                record.Payload,
                VaultJsonContext.Default.FolderPayload,
                PayloadSerializer.AssociatedDataFor(Scope, record.Id));

            folders.Add(new Folder
            {
                Id = record.Id,
                Name = payload.Name,
                Glyph = payload.Glyph,
                SortOrder = record.SortOrder,
                CreatedAt = record.CreatedAt,
                UpdatedAt = record.UpdatedAt,
            });
        }

        return folders;
    }

    public async Task<Folder> CreateAsync(
        string name,
        string glyph,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        DateTimeOffset now = clock.UtcNow;
        var folder = new Folder
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Glyph = glyph,
            SortOrder = 0,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await repository.InsertAsync(ToRecord(folder), cancellationToken).ConfigureAwait(false);
        return folder;
    }

    public async Task UpdateAsync(Folder folder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folder);

        folder.UpdatedAt = clock.UtcNow;
        await repository.UpdateAsync(ToRecord(folder), cancellationToken).ConfigureAwait(false);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.DeleteAsync(id, cancellationToken);

    private FolderRecord ToRecord(Folder folder)
    {
        byte[] payload = serializer.Seal(
            new FolderPayload { Name = folder.Name, Glyph = folder.Glyph },
            VaultJsonContext.Default.FolderPayload,
            PayloadSerializer.AssociatedDataFor(Scope, folder.Id));

        return new FolderRecord(folder.Id, payload, folder.SortOrder, folder.CreatedAt, folder.UpdatedAt);
    }
}
