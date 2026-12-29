namespace Bevel.Marketing.Data;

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

        var team = plans.FirstOrDefault(p => p.PerSeat);
        var savings = team is { MonthlyDollars: > 0 }
            ? (int)Math.Round((1.0 - (double)team.AnnualDollars / team.MonthlyDollars) * 100)
            : 0;

        var metrics = new MarketingMetrics(
            PlanCount: plans.Count,
            ChangelogCount: changelog.Count,
            FastestColdBuildMs: benchmarks.Min(b => b.ColdBuildMs),
            SlowestColdBuildMs: benchmarks.Max(b => b.ColdBuildMs),
            LatestVersion: product.CurrentVersion,
            AnnualSavingsPercent: savings);

        return Task.FromResult(metrics);
    }
}
