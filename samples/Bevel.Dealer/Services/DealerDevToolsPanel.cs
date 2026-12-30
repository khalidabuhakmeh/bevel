using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Dealer.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) showing showroom stock and inspection scores.</summary>
public sealed class DealerDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "dealer.inventory";
    public string Title => "Inventory";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Vehicles.Select(vehicle =>
        {
            var score = data.Inspections.Where(item => item.VehicleSlug == vehicle.Slug).Sum(item => item.Score);
            return (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Mono(vehicle.StockNumber),
                DevToolsCell.Plain(vehicle.FullTitle),
                DevToolsCell.Plain(DealerFormatting.Price(vehicle.PriceDollars)),
                DevToolsCell.Mono($"{score}/100"),
                DevToolsCell.Badge(vehicle.Available ? "available" : "sold",
                    vehicle.Available ? DevToolsTone.Success : DevToolsTone.Warning)
            ];
        }).ToList();

        var table = new DevToolsTableBlock(["Stock", "Vehicle", "Price", "Score", "Status"], rows, "Showroom floor");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.AvailableCount} available · {data.Stats.SoldCount} sold · avg {data.Stats.AverageInspectionScore}/100",
            table));
    }
}
