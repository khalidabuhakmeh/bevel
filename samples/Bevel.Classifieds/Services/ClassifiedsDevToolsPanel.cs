using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Classifieds.Services;

public sealed class ClassifiedsDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "classifieds.board";
    public string Title => "Listings";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Listings.Select(l => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono(l.ListingId),
            DevToolsCell.Plain(l.Title),
            DevToolsCell.Plain(l.Category.Name),
            DevToolsCell.Plain(l.Neighborhood.Name),
            DevToolsCell.Badge(l.PriceDisplay, l.IsFree ? DevToolsTone.Success : DevToolsTone.Info)
        ]).ToList();

        var table = new DevToolsTableBlock(["ID", "Title", "Category", "Neighborhood", "Price"], rows, "Active board");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.ListingCount} active · {data.Stats.FreeCount} free · avg paid ${data.Stats.AveragePaidPriceDollars}",
            table));
    }
}
