using Keyward.Core.Models;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// The countdown the trash shows the user. Getting this wrong either erases an entry
/// while the screen still promises days of grace, or promises grace that has expired.
/// </summary>
public sealed class TrashPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cutoff_IsTheRetentionWindowBeforeNow()
    {
        Assert.Equal(Now.AddDays(-TrashPolicy.RetentionDays), TrashPolicy.CutoffFrom(Now));
    }

    [Fact]
    public void JustDeleted_HasTheWholeWindowLeft()
    {
        Assert.Equal(TrashPolicy.RetentionDays, TrashPolicy.DaysRemaining(Now, Now));
    }

    [Fact]
    public void PartwayThrough_CountsDownWholeDays()
    {
        DateTimeOffset deletedAt = Now.AddDays(-10);

        Assert.Equal(TrashPolicy.RetentionDays - 10, TrashPolicy.DaysRemaining(deletedAt, Now));
    }

    [Fact]
    public void WithinTheFinalDay_ReportsZeroRatherThanRoundingUpToOne()
    {
        DateTimeOffset deletedAt = Now.AddDays(-TrashPolicy.RetentionDays);

        Assert.Equal(0, TrashPolicy.DaysRemaining(deletedAt, Now));
    }

    [Fact]
    public void PastTheWindow_NeverGoesNegative()
    {
        DateTimeOffset deletedAt = Now.AddDays(-(TrashPolicy.RetentionDays + 40));

        Assert.Equal(0, TrashPolicy.DaysRemaining(deletedAt, Now));
    }
}
