using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Podcast.Services;

public sealed class PodcastDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "podcast.episodes";
    public string Title => "Episodes";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Episodes.Select(e => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono($"#{e.Number:00}"),
            DevToolsCell.Plain(e.Title),
            DevToolsCell.Mono($"S{e.Season.Number}"),
            DevToolsCell.Plain(DurationFormat.Minutes(e.DurationSeconds)),
            DevToolsCell.Badge($"{e.Chapters.Count} ch", DevToolsTone.Success)
        ]).ToList();

        var table = new DevToolsTableBlock(["No.", "Title", "Season", "Length", "Chapters"], rows, "Episode catalog");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.EpisodeCount} episodes · {data.Stats.TotalMinutes} min · {data.Stats.GuestCount} guests",
            table));
    }
}
