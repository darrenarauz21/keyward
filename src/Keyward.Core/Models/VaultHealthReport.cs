namespace Keyward.Core.Models;

/// <summary>Aggregated result of the vault audit.</summary>
public sealed record VaultHealthReport(
    IReadOnlyList<VaultHealthIssue> Issues,
    int TotalEntries)
{
    /// <summary>Issue kinds counted against the score, one weight each.</summary>
    private const int WeightedKinds = 4;

    public int WeakCount => Count(VaultHealthIssueKind.WeakPassword);

    public int ReusedCount => Count(VaultHealthIssueKind.ReusedPassword);

    public int StaleCount => Count(VaultHealthIssueKind.StalePassword);

    public int MissingPasswordCount => Count(VaultHealthIssueKind.MissingPassword);

    public int ExpiredCount => Count(VaultHealthIssueKind.Expired);

    public int ExpiringSoonCount => Count(VaultHealthIssueKind.ExpiringSoon);

    /// <summary>0-100 score. 100 means no issue was detected.</summary>
    public int Score => TotalEntries == 0
        ? 100
        : Math.Clamp(100 - (int)Math.Round(Issues.Count * 100d / (TotalEntries * (double)WeightedKinds)), 0, 100);

    private int Count(VaultHealthIssueKind kind) => Issues.Count(issue => issue.Kind == kind);
}

public enum VaultHealthIssueKind
{
    WeakPassword,
    ReusedPassword,
    StalePassword,
    MissingPassword,

    /// <summary>Past its expiry date.</summary>
    Expired,

    /// <summary>Inside the notice window before its expiry date.</summary>
    ExpiringSoon,
}

public sealed record VaultHealthIssue(Guid EntryId, string Title, VaultHealthIssueKind Kind);
