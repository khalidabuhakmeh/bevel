namespace Bevel.Fundraiser.Data;

[DependsOn("Campaign", "Backers")]
public sealed class CampaignTotalsLoader : IBevelDataLoader<CampaignTotals>
{
    public string Name => "Totals";

    public Task<CampaignTotals> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var campaign = context.Get<CampaignConfig>("Campaign");
        var backers = context.Get<IReadOnlyList<BackerPledge>>("Backers");

        var raised = backers.Sum(b => b.AmountDollars);
        var pct = campaign.GoalDollars > 0 ? (int)Math.Round(raised * 100.0 / campaign.GoalDollars) : 0;
        var claimed = backers
            .Where(b => !string.IsNullOrWhiteSpace(b.TierSlug))
            .GroupBy(b => b.TierSlug!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        var today = new DateOnly(2026, 12, 29);
        var daysLeft = Math.Max(0, campaign.EndDate.DayNumber - today.DayNumber);

        return Task.FromResult(new CampaignTotals(
            TotalRaisedDollars: raised,
            GoalDollars: campaign.GoalDollars,
            RemainingDollars: Math.Max(0, campaign.GoalDollars - raised),
            PercentFunded: pct,
            BackerCount: backers.Count,
            DaysRemaining: daysLeft,
            ClaimedByTier: claimed));
    }
}
