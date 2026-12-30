using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Band.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) showing tour dates and release counts.</summary>
public sealed class BandDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "band.tour";
    public string Title => "Tour & Music";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Tour.Select(show => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono(show.Date.ToString("yyyy-MM-dd")),
            DevToolsCell.Plain(show.City),
            DevToolsCell.Plain(show.Venue),
            DevToolsCell.Badge(show.Status, show.Status.Contains("Sold", StringComparison.OrdinalIgnoreCase)
                ? DevToolsTone.Warning : DevToolsTone.Success)
        ]).ToList();

        var table = new DevToolsTableBlock(["Date", "City", "Venue", "Status"], rows, "Tour dates");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.ReleaseCount} releases · {data.Stats.TotalTracks} tracks · {data.Stats.UpcomingShows} shows",
            table));
    }
}
