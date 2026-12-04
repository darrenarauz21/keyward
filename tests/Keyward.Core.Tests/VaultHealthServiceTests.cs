using Keyward.Core.Abstractions;
using Keyward.Core.Models;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class VaultHealthServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeCredentialService credentials = new();
    private readonly FakeAppSettingsService settings = new();
    private readonly VaultHealthService service;

    public VaultHealthServiceTests() => service = new VaultHealthService(
        credentials,
        new PasswordStrengthEvaluator(),
        settings,
        new FixedClock(Now));

    [Fact]
    public async Task AnalyzeAsync_FlagsAnOldPasswordThatInheritsTheGlobalThreshold()
    {
        credentials.Add(Entry("Antigua", "7#kQr%2vLm@9Xz!Wp4Td", passwordUpdatedAt: Now.AddDays(-500)));

        VaultHealthReport report = await service.AnalyzeAsync();

        Assert.Equal(1, report.StaleCount);
    }

    [Fact]
    public async Task AnalyzeAsync_StaysSilentOnAPerpetualEntry()
    {
        CredentialEntry entry = Entry("Clave de terceros", "7#kQr%2vLm@9Xz!Wp4Td",
            passwordUpdatedAt: Now.AddDays(-500));
        entry.Secret.Expiry = ExpiryPolicy.Perpetual;
        credentials.Add(entry);

        VaultHealthReport report = await service.AnalyzeAsync();

        Assert.Equal(0, report.StaleCount);
        Assert.Empty(report.Issues);
        Assert.Equal(100, report.Score);
    }

    [Fact]
    public async Task AnalyzeAsync_ReportsAnExpiredKey()
    {
        CredentialEntry entry = Entry("Caducada", "7#kQr%2vLm@9Xz!Wp4Td");
        entry.Secret.Expiry = new ExpiryPolicy { Mode = ExpiryMode.ExpiresOn, ExpiresOn = Now.AddDays(-2) };
        credentials.Add(entry);

        VaultHealthReport report = await service.AnalyzeAsync();

        Assert.Equal(1, report.ExpiredCount);
        Assert.Equal(0, report.StaleCount);
    }

    [Fact]
    public async Task AnalyzeAsync_ReportsAKeyInsideItsNoticeWindow()
    {
        CredentialEntry entry = Entry("Por caducar", "7#kQr%2vLm@9Xz!Wp4Td");
        entry.Secret.Expiry = new ExpiryPolicy
        {
            Mode = ExpiryMode.ExpiresOn,
            ExpiresOn = Now.AddDays(5),
            NoticeDays = 30,
        };
        credentials.Add(entry);

        VaultHealthReport report = await service.AnalyzeAsync();

        Assert.Equal(1, report.ExpiringSoonCount);
        Assert.Equal(0, report.ExpiredCount);
    }

    [Fact]
    public async Task AnalyzeAsync_DoesNotScoreAnApiKeyAsWeak()
    {
        // Short and without symbols, which the human-password heuristic dislikes.
        CredentialEntry entry = Entry("Token", "abcdefghijklmnop");
        entry.Secret.Kind = CredentialKind.ApiKey;
        credentials.Add(entry);

        VaultHealthReport report = await service.AnalyzeAsync();

        Assert.Equal(0, report.WeakCount);
    }

    [Fact]
    public async Task AnalyzeAsync_StillFlagsAWeakLoginPassword()
    {
        credentials.Add(Entry("Correo", "password123"));

        VaultHealthReport report = await service.AnalyzeAsync();

        Assert.Equal(1, report.WeakCount);
    }

    [Fact]
    public async Task AnalyzeAsync_DoesNotAskASecureNoteForAPassword()
    {
        CredentialEntry entry = Entry("Nota", string.Empty);
        entry.Secret.Kind = CredentialKind.SecureNote;
        credentials.Add(entry);

        VaultHealthReport report = await service.AnalyzeAsync();

        Assert.Equal(0, report.MissingPasswordCount);
    }

    [Fact]
    public async Task AnalyzeAsync_FlagsAReusedPassword()
    {
        credentials.Add(Entry("Uno", "7#kQr%2vLm@9Xz!Wp4Td"));
        credentials.Add(Entry("Dos", "7#kQr%2vLm@9Xz!Wp4Td"));

        VaultHealthReport report = await service.AnalyzeAsync();

        Assert.Equal(2, report.ReusedCount);
    }

    private static CredentialEntry Entry(
        string title,
        string password,
        DateTimeOffset? passwordUpdatedAt = null) => new()
        {
            Id = Guid.NewGuid(),
            CreatedAt = Now.AddDays(-1),
            UpdatedAt = Now,
            PasswordUpdatedAt = passwordUpdatedAt ?? Now,
            Secret = new CredentialSecret { Title = title, Password = password },
        };
}
