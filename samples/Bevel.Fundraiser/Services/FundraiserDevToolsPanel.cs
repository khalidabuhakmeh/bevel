using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Fundraiser.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) tracking reward tier claims and progress.</summary>
public sealed class FundraiserDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "fundraiser.campaign";
    public string Title => "Campaign";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Tiers.Select(tier =>
        {
            var claimed = data.Totals.ClaimedByTier.TryGetValue(tier.Slug, out var count) ? count : 0;
            return (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Plain(tier.Title),
                DevToolsCell.Mono($"${tier.AmountDollars:N0}"),
                DevToolsCell.Mono($"{claimed}/{tier.Limit}"),
                DevToolsCell.Badge(claimed < tier.Limit ? "open" : "full",
                    claimed < tier.Limit ? DevToolsTone.Success : DevToolsTone.Warning)
            ];
        }).ToList();

        var table = new DevToolsTableBlock(["Tier", "Pledge", "Claimed", "Status"], rows, "Reward tiers");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"${data.Totals.TotalRaisedDollars:N0} / ${data.Totals.GoalDollars:N0} ({data.Totals.PercentFunded}%) · {data.Totals.BackerCount} backers",
            table));
    }
}
