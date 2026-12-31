namespace Bevel.Marketing.Data;

public sealed record MarketingMetrics(
    int PlanCount,
    int ChangelogCount,
    int FastestColdBuildMs,
    int SlowestColdBuildMs,
    string LatestVersion,
    int AnnualSavingsPercent);
