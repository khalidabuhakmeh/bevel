namespace Bevel.Fundraiser.Data;

public sealed record CampaignTotals(
    int TotalRaisedDollars,
    int GoalDollars,
    int RemainingDollars,
    int PercentFunded,
    int BackerCount,
    int DaysRemaining,
    IReadOnlyDictionary<string, int> ClaimedByTier);
