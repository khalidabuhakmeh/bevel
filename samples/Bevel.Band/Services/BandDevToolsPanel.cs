using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Band.Services;

public sealed class BandDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "band.tour";
    public string Title => "Tour & Music";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Tour.Select(s => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono(s.Date.ToString("yyyy-MM-dd")),
            DevToolsCell.Plain(s.City),
            DevToolsCell.Plain(s.Venue),
            DevToolsCell.Badge(s.Status, s.Status.Contains("Sold", StringComparison.OrdinalIgnoreCase)
                ? DevToolsTone.Warning : DevToolsTone.Success)
        ]).ToList();

        var table = new DevToolsTableBlock(["Date", "City", "Venue", "Status"], rows, "Tour dates");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.ReleaseCount} releases · {data.Stats.TotalTracks} tracks · {data.Stats.UpcomingShows} shows",
            table));
    }
}
