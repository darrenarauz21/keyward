using Keyward.Core.Models;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class ExpiryPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Default_InheritsTheGlobalThreshold()
    {
        var policy = new ExpiryPolicy();

        Assert.Equal(ExpiryMode.Inherit, policy.Mode);
        Assert.False(policy.SuppressesAgeWarnings);
        Assert.False(policy.IsExpired(Now));
        Assert.False(policy.IsExpiringSoon(Now));
    }

    [Fact]
    public void Perpetual_NeverWarns()
    {
        ExpiryPolicy policy = ExpiryPolicy.Perpetual;

        Assert.True(policy.SuppressesAgeWarnings);
        Assert.False(policy.IsExpired(Now));
        Assert.False(policy.IsExpiringSoon(Now));
    }

    [Fact]
    public void ExpiresOn_ReportsExpiredOnceThePastIsReached()
    {
        var policy = new ExpiryPolicy { Mode = ExpiryMode.ExpiresOn, ExpiresOn = Now.AddDays(-1) };

        Assert.True(policy.IsExpired(Now));
        Assert.False(policy.IsExpiringSoon(Now));
    }

    [Fact]
    public void ExpiresOn_ReportsExpiringInsideTheNoticeWindow()
    {
        var policy = new ExpiryPolicy
        {
            Mode = ExpiryMode.ExpiresOn,
            ExpiresOn = Now.AddDays(10),
            NoticeDays = 30,
        };

        Assert.False(policy.IsExpired(Now));
        Assert.True(policy.IsExpiringSoon(Now));
    }

    [Fact]
    public void ExpiresOn_StaysQuietBeyondTheNoticeWindow()
    {
        var policy = new ExpiryPolicy
        {
            Mode = ExpiryMode.ExpiresOn,
            ExpiresOn = Now.AddDays(90),
            NoticeDays = 30,
        };

        Assert.False(policy.IsExpired(Now));
        Assert.False(policy.IsExpiringSoon(Now));
    }

    [Fact]
    public void ExpiresOn_OnTheExactDateCountsAsExpired()
    {
        var policy = new ExpiryPolicy { Mode = ExpiryMode.ExpiresOn, ExpiresOn = Now };

        Assert.True(policy.IsExpired(Now));
    }

    [Fact]
    public void Clone_CopiesEveryField()
    {
        var policy = new ExpiryPolicy
        {
            Mode = ExpiryMode.ExpiresOn,
            ExpiresOn = Now.AddDays(5),
            NoticeDays = 7,
        };

        ExpiryPolicy copy = policy.Clone();
        copy.NoticeDays = 99;

        Assert.Equal(ExpiryMode.ExpiresOn, copy.Mode);
        Assert.Equal(policy.ExpiresOn, copy.ExpiresOn);
        Assert.Equal(7, policy.NoticeDays);
    }
}
