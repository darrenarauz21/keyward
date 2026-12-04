using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>Presents the result of the vault audit.</summary>
public sealed partial class HealthViewModel : ObservableViewModel
{
    private readonly IVaultHealthService healthService;
    private readonly ILocalizationService localization;

    public HealthViewModel(IVaultHealthService healthService, ILocalizationService localization)
    {
        this.healthService = healthService;
        this.localization = localization;
    }

    public ObservableCollection<HealthIssueItem> Issues { get; } = [];

    [ObservableProperty]
    private int score = 100;

    [ObservableProperty]
    private int weakCount;

    [ObservableProperty]
    private int reusedCount;

    [ObservableProperty]
    private int staleCount;

    [ObservableProperty]
    private int expiredCount;

    [ObservableProperty]
    private int expiringSoonCount;

    [ObservableProperty]
    private int totalEntries;

    public bool HasIssues => Issues.Count > 0;

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            VaultHealthReport report = await healthService.AnalyzeAsync(cancellationToken);

            Score = report.Score;
            WeakCount = report.WeakCount;
            ReusedCount = report.ReusedCount;
            StaleCount = report.StaleCount;
            ExpiredCount = report.ExpiredCount;
            ExpiringSoonCount = report.ExpiringSoonCount;
            TotalEntries = report.TotalEntries;

            Issues.Clear();

            // Expired first: those are the ones that are already costing something.
            foreach (VaultHealthIssue issue in report.Issues
                .OrderByDescending(i => i.Kind == VaultHealthIssueKind.Expired)
                .ThenByDescending(i => i.Kind == VaultHealthIssueKind.ExpiringSoon)
                .ThenBy(i => i.Kind)
                .ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase))
            {
                Issues.Add(new HealthIssueItem(
                    issue.EntryId,
                    issue.Title,
                    localization.GetString($"Health_Issue_{issue.Kind}"),
                    issue.Kind));
            }

            OnPropertyChanged(nameof(HasIssues));
        }
        finally
        {
            IsBusy = false;
        }
    }
}

/// <summary>Row of the audit list.</summary>
public sealed record HealthIssueItem(Guid EntryId, string Title, string Description, VaultHealthIssueKind Kind);
