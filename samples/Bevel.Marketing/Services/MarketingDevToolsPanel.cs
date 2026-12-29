using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Marketing.Services;

public sealed class MarketingDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "marketing.product";
    public string Title => "Product";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Plans.Select(p => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Plain(p.Name),
            DevToolsCell.Mono($"${p.MonthlyDollars}{p.PriceUnit}"),
            DevToolsCell.Mono($"${p.AnnualDollars}{p.PriceUnit}"),
            DevToolsCell.Plain(p.Retention),
            DevToolsCell.Badge(p.Recommended ? "recommended" : "active",
                p.Recommended ? DevToolsTone.Success : DevToolsTone.Info)
        ]).ToList();

        var table = new DevToolsTableBlock(["Plan", "Monthly", "Annual", "Retention", "Status"], rows, "Pricing tiers");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"v{data.Metrics.LatestVersion} · {data.Metrics.PlanCount} plans · {data.Metrics.ChangelogCount} releases · {data.Metrics.FastestColdBuildMs} ms cold build",
            table));
    }
}
