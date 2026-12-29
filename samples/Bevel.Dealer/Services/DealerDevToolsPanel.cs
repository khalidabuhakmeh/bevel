using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Dealer.Services;

public sealed class DealerDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "dealer.inventory";
    public string Title => "Inventory";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Vehicles.Select(v =>
        {
            var score = data.Inspections.Where(i => i.VehicleSlug == v.Slug).Sum(i => i.Score);
            return (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Mono(v.StockNumber),
                DevToolsCell.Plain(v.FullTitle),
                DevToolsCell.Plain(DealerFormatting.Price(v.PriceDollars)),
                DevToolsCell.Mono($"{score}/100"),
                DevToolsCell.Badge(v.Available ? "available" : "sold",
                    v.Available ? DevToolsTone.Success : DevToolsTone.Warning)
            ];
        }).ToList();

        var table = new DevToolsTableBlock(["Stock", "Vehicle", "Price", "Score", "Status"], rows, "Showroom floor");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.AvailableCount} available · {data.Stats.SoldCount} sold · avg {data.Stats.AverageInspectionScore}/100",
            table));
    }
}
