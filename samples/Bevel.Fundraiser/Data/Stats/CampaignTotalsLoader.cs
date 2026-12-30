namespace Bevel.Fundraiser.Data;

/// <summary>Totals backer pledges, funding percentage, and reward tier counts after Campaign and Backers load.</summary>
[DependsOn("Campaign", "Backers")]
public sealed class CampaignTotalsLoader : IBevelDataLoader<CampaignTotals>
{
    // Pinned so static sample builds always show an active countdown rather than 0 days left.
    private static readonly DateOnly ReferenceDate = new(2026, 12, 29);

    public string Name => "Totals";

    public Task<CampaignTotals> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var campaign = context.Get<CampaignConfig>("Campaign");
        var backers = context.Get<IReadOnlyList<BackerPledge>>("Backers");

        var raisedDollars = backers.Sum(backer => backer.AmountDollars);
        var percentFunded = campaign.GoalDollars > 0 ? (int)Math.Round(raisedDollars * 100.0 / campaign.GoalDollars) : 0;
        var claimedByTier = backers
            .Where(backer => !string.IsNullOrWhiteSpace(backer.TierSlug))
            .GroupBy(backer => backer.TierSlug!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

        var daysRemaining = Math.Max(0, campaign.EndDate.DayNumber - ReferenceDate.DayNumber);

        return Task.FromResult(new CampaignTotals(
            TotalRaisedDollars: raisedDollars,
            GoalDollars: campaign.GoalDollars,
            RemainingDollars: Math.Max(0, campaign.GoalDollars - raisedDollars),
            PercentFunded: percentFunded,
            BackerCount: backers.Count,
            DaysRemaining: daysRemaining,
            ClaimedByTier: claimedByTier));
    }
}
