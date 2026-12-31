using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Marketing.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) showing pricing tiers and build metrics.</summary>
public sealed class MarketingDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "marketing.product";
    public string Title => "Product";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Plans.Select(plan => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Plain(plan.Name),
            DevToolsCell.Mono($"${plan.MonthlyDollars}{plan.PriceUnit}"),
            DevToolsCell.Mono($"${plan.AnnualDollars}{plan.PriceUnit}"),
            DevToolsCell.Plain(plan.Retention),
            DevToolsCell.Badge(plan.Recommended ? "recommended" : "active",
                plan.Recommended ? DevToolsTone.Success : DevToolsTone.Info)
        ]).ToList();

        var table = new DevToolsTableBlock(["Plan", "Monthly", "Annual", "Retention", "Status"], rows, "Pricing tiers");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"v{data.Metrics.LatestVersion} · {data.Metrics.PlanCount} plans · {data.Metrics.ChangelogCount} releases · {data.Metrics.FastestColdBuildMs} ms cold build",
            table));
    }
}
