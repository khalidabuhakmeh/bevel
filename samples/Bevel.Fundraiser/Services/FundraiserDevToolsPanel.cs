using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Fundraiser.Services;

public sealed class FundraiserDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "fundraiser.campaign";
    public string Title => "Campaign";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Tiers.Select(t =>
        {
            var claimed = data.Totals.ClaimedByTier.TryGetValue(t.Slug, out var c) ? c : 0;
            return (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Plain(t.Title),
                DevToolsCell.Mono($"${t.AmountDollars:N0}"),
                DevToolsCell.Mono($"{claimed}/{t.Limit}"),
                DevToolsCell.Badge(claimed < t.Limit ? "open" : "full",
                    claimed < t.Limit ? DevToolsTone.Success : DevToolsTone.Warning)
            ];
        }).ToList();

        var table = new DevToolsTableBlock(["Tier", "Pledge", "Claimed", "Status"], rows, "Reward tiers");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"${data.Totals.TotalRaisedDollars:N0} / ${data.Totals.GoalDollars:N0} ({data.Totals.PercentFunded}%) · {data.Totals.BackerCount} backers",
            table));
    }
}
