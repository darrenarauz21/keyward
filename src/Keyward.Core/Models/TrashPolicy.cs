namespace Keyward.Core.Models;

/// <summary>How long a deleted entry stays recoverable before it is erased for good.</summary>
public static class TrashPolicy
{
    /// <summary>
    /// Deliberately not a user setting. A retention window someone can shorten is a
    /// retention window an accidental click can shorten, and the point of the trash is
    /// to survive exactly that kind of mistake.
    /// </summary>
    public const int RetentionDays = 30;

    public static TimeSpan Retention => TimeSpan.FromDays(RetentionDays);

    /// <summary>Entries deleted before this instant are past the retention window.</summary>
    public static DateTimeOffset CutoffFrom(DateTimeOffset now) => now - Retention;

    /// <summary>
    /// Whole days left before <paramref name="deletedAt"/> is purged, never negative.
    /// Zero means the entry is on its last day, not that it is already gone.
    /// </summary>
    public static int DaysRemaining(DateTimeOffset deletedAt, DateTimeOffset now)
    {
        TimeSpan left = (deletedAt + Retention) - now;
        return left <= TimeSpan.Zero ? 0 : (int)Math.Ceiling(left.TotalDays);
    }
}

/// <summary>An entry in the trash, with the metadata the trash view needs to show it.</summary>
public sealed class DeletedCredential
{
    public required CredentialEntry Entry { get; init; }

    public required DateTimeOffset DeletedAt { get; init; }

    /// <summary>Whole days before this entry is erased for good.</summary>
    public required int DaysRemaining { get; init; }
}
