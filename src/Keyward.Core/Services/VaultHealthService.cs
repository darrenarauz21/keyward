using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Audits the open vault for weak, reused, missing, ageing and expiring credentials.
///
/// Entries marked perpetual are excluded from every age and expiry warning. An
/// audit that keeps flagging third-party keys nobody here can rotate is an audit
/// people stop reading, which costs more than the warnings are worth.
/// </summary>
public sealed class VaultHealthService(
    ICredentialService credentialService,
    IPasswordStrengthEvaluator strengthEvaluator,
    IAppSettingsService settingsService,
    IClock clock) : IVaultHealthService
{
    private readonly ICredentialService credentialService = credentialService;
    private readonly IPasswordStrengthEvaluator strengthEvaluator = strengthEvaluator;
    private readonly IAppSettingsService settingsService = settingsService;
    private readonly IClock clock = clock;

    public async Task<VaultHealthReport> AnalyzeAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CredentialEntry> entries = await credentialService.GetAllAsync(cancellationToken)
            .ConfigureAwait(false);
        AppSettings settings = await settingsService.LoadAsync(cancellationToken).ConfigureAwait(false);

        var issues = new List<VaultHealthIssue>();

        Dictionary<string, int> passwordUsage = entries
            .Where(e => !string.IsNullOrEmpty(e.Secret.Password))
            .GroupBy(e => e.Secret.Password, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        DateTimeOffset now = clock.UtcNow;
        DateTimeOffset staleThreshold = now.AddDays(-settings.PasswordAgeWarningDays);

        foreach (CredentialEntry entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            issues.AddRange(Inspect(entry, passwordUsage, now, staleThreshold));
        }

        return new VaultHealthReport(issues, entries.Count);
    }

    private IEnumerable<VaultHealthIssue> Inspect(
        CredentialEntry entry,
        Dictionary<string, int> passwordUsage,
        DateTimeOffset now,
        DateTimeOffset staleThreshold)
    {
        string title = entry.Secret.Title;
        ExpiryPolicy expiry = entry.Secret.Expiry;

        if (string.IsNullOrEmpty(entry.Secret.Password))
        {
            // A note is meant to have no secret, so it is not a finding.
            if (entry.Secret.Kind != CredentialKind.SecureNote)
            {
                yield return new VaultHealthIssue(entry.Id, title, VaultHealthIssueKind.MissingPassword);
            }

            yield break;
        }

        PasswordStrengthResult strength = strengthEvaluator.Evaluate(entry.Secret.Password);

        // Machine credentials are random by construction; scoring them like a human
        // password produces false positives on perfectly good high-entropy keys.
        if (entry.Secret.Kind != CredentialKind.ApiKey && strength.Level <= PasswordStrengthLevel.Weak)
        {
            yield return new VaultHealthIssue(entry.Id, title, VaultHealthIssueKind.WeakPassword);
        }

        if (passwordUsage.TryGetValue(entry.Secret.Password, out int usage) && usage > 1)
        {
            yield return new VaultHealthIssue(entry.Id, title, VaultHealthIssueKind.ReusedPassword);
        }

        if (expiry.SuppressesAgeWarnings)
        {
            yield break;
        }

        if (expiry.IsExpired(now))
        {
            yield return new VaultHealthIssue(entry.Id, title, VaultHealthIssueKind.Expired);
        }
        else if (expiry.IsExpiringSoon(now))
        {
            yield return new VaultHealthIssue(entry.Id, title, VaultHealthIssueKind.ExpiringSoon);
        }
        else if (expiry.Mode == ExpiryMode.Inherit && entry.PasswordUpdatedAt < staleThreshold)
        {
            yield return new VaultHealthIssue(entry.Id, title, VaultHealthIssueKind.StalePassword);
        }
    }
}
