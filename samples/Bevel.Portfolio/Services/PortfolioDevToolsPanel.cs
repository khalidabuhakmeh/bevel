using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Portfolio.Services;

public sealed class PortfolioDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "portfolio.catalog";
    public string Title => "Catalog";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Works.Select(w => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono(w.CatalogNumber),
            DevToolsCell.Plain(w.Title),
            DevToolsCell.Plain(w.Medium),
            DevToolsCell.Mono(w.Year.ToString()),
            DevToolsCell.Badge(w.Available ? "available" : "collected",
                w.Available ? DevToolsTone.Success : DevToolsTone.Warning)
        ]).ToList();

        var table = new DevToolsTableBlock(["Catalog", "Title", "Medium", "Year", "Status"], rows, "Works");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.TotalWorks} works · {data.Stats.AvailableWorks} available · {data.Stats.ExhibitionCount} exhibitions",
            table));
    }
}
