using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Classifieds.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) listing active board entries.</summary>
public sealed class ClassifiedsDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "classifieds.board";
    public string Title => "Listings";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Listings.Select(listing => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono(listing.ListingId),
            DevToolsCell.Plain(listing.Title),
            DevToolsCell.Plain(listing.Category.Name),
            DevToolsCell.Plain(listing.Neighborhood.Name),
            DevToolsCell.Badge(listing.PriceDisplay, listing.IsFree ? DevToolsTone.Success : DevToolsTone.Info)
        ]).ToList();

        var table = new DevToolsTableBlock(["ID", "Title", "Category", "Neighborhood", "Price"], rows, "Active board");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.ListingCount} active · {data.Stats.FreeCount} free · avg paid ${data.Stats.AveragePaidPriceDollars}",
            table));
    }
}
