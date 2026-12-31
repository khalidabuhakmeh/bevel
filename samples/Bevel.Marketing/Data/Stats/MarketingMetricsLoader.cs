namespace Bevel.Marketing.Data;

/// <summary>Derives benchmark bounds and annual billing savings after Plans, Changelog, Benchmarks, and Product load.</summary>
[DependsOn("Plans", "Changelog", "Benchmarks", "Product")]
public sealed class MarketingMetricsLoader : IBevelDataLoader<MarketingMetrics>
{
    public string Name => "Metrics";

    public Task<MarketingMetrics> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var plans = context.Get<IReadOnlyList<PricingPlan>>("Plans");
        var changelog = context.Get<IReadOnlyList<ChangelogEntry>>("Changelog");
        var benchmarks = context.Get<IReadOnlyList<BenchmarkRow>>("Benchmarks");
        var product = context.Get<ProductConfig>("Product");

        var teamPlan = plans.FirstOrDefault(plan => plan.PerSeat);
        var annualSavingsPercent = teamPlan is { MonthlyDollars: > 0 }
            ? (int)Math.Round((1.0 - (double)teamPlan.AnnualDollars / teamPlan.MonthlyDollars) * 100)
            : 0;

        var metrics = new MarketingMetrics(
            PlanCount: plans.Count,
            ChangelogCount: changelog.Count,
            FastestColdBuildMs: benchmarks.Min(row => row.ColdBuildMs),
            SlowestColdBuildMs: benchmarks.Max(row => row.ColdBuildMs),
            LatestVersion: product.CurrentVersion,
            AnnualSavingsPercent: annualSavingsPercent);

        return Task.FromResult(metrics);
    }
}
