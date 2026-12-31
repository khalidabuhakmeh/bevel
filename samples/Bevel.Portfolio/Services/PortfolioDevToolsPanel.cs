using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Portfolio.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) listing works and availability.</summary>
public sealed class PortfolioDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "portfolio.catalog";
    public string Title => "Catalog";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Works.Select(artwork => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono(artwork.CatalogNumber),
            DevToolsCell.Plain(artwork.Title),
            DevToolsCell.Plain(artwork.Medium),
            DevToolsCell.Mono(artwork.Year.ToString()),
            DevToolsCell.Badge(artwork.Available ? "available" : "collected",
                artwork.Available ? DevToolsTone.Success : DevToolsTone.Warning)
        ]).ToList();

        var table = new DevToolsTableBlock(["Catalog", "Title", "Medium", "Year", "Status"], rows, "Works");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.TotalWorks} works · {data.Stats.AvailableWorks} available · {data.Stats.ExhibitionCount} exhibitions",
            table));
    }
}
