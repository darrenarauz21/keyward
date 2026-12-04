namespace Keyward.Core.Models;

/// <summary>How an entry decides whether it is getting old.</summary>
public enum ExpiryMode
{
    /// <summary>Uses the global age threshold. Default, and what every existing entry does.</summary>
    Inherit = 0,

    /// <summary>Warns as a concrete date approaches.</summary>
    ExpiresOn = 1,

    /// <summary>
    /// Never warns. For credentials the user does not control and cannot rotate, where
    /// an alert is pure noise and teaches people to ignore the audit.
    /// </summary>
    Never = 2,
}

/// <summary>
/// Per-entry expiry. The global setting alone was too blunt: it flagged every old
/// credential, including third-party keys nobody here can rotate.
/// </summary>
public sealed class ExpiryPolicy
{
    /// <summary>Days before the date at which the audit starts warning.</summary>
    public const int DefaultNoticeDays = 30;

    public ExpiryMode Mode { get; set; } = ExpiryMode.Inherit;

    /// <summary>Only meaningful when <see cref="Mode"/> is <see cref="ExpiryMode.ExpiresOn"/>.</summary>
    public DateTimeOffset? ExpiresOn { get; set; }

    /// <summary>Days of warning before <see cref="ExpiresOn"/>.</summary>
    public int NoticeDays { get; set; } = DefaultNoticeDays;

    public static ExpiryPolicy Perpetual => new() { Mode = ExpiryMode.Never };

    /// <summary>True when the audit must stay silent about this entry's age.</summary>
    public bool SuppressesAgeWarnings => Mode == ExpiryMode.Never;

    /// <summary>Already past its date at <paramref name="now"/>.</summary>
    public bool IsExpired(DateTimeOffset now) =>
        Mode == ExpiryMode.ExpiresOn && ExpiresOn is { } date && date <= now;

    /// <summary>Inside the notice window but not yet past the date.</summary>
    public bool IsExpiringSoon(DateTimeOffset now) =>
        Mode == ExpiryMode.ExpiresOn
        && ExpiresOn is { } date
        && date > now
        && date <= now.AddDays(Math.Max(NoticeDays, 0));

    public ExpiryPolicy Clone() => new()
    {
        Mode = Mode,
        ExpiresOn = ExpiresOn,
        NoticeDays = NoticeDays,
    };
}
