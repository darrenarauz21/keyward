namespace Keyward.Core.Models;

/// <summary>Logical grouping of entries. The name is stored encrypted.</summary>
public sealed class Folder
{
    public required Guid Id { get; init; }

    public required string Name { get; set; }

    public string Glyph { get; set; } = "";

    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; set; }
}
