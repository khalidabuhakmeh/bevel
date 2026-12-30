using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Podcast.Services;

/// <summary>Custom Bevel dev-tools panel (Development only) listing the episode catalog.</summary>
public sealed class PodcastDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "podcast.episodes";
    public string Title => "Episodes";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Episodes.Select(episode => (IReadOnlyList<DevToolsCell>)
        [
            DevToolsCell.Mono($"#{episode.Number:00}"),
            DevToolsCell.Plain(episode.Title),
            DevToolsCell.Mono($"S{episode.Season.Number}"),
            DevToolsCell.Plain(DurationFormat.Minutes(episode.DurationSeconds)),
            DevToolsCell.Badge($"{episode.Chapters.Count} ch", DevToolsTone.Success)
        ]).ToList();

        var table = new DevToolsTableBlock(["No.", "Title", "Season", "Length", "Chapters"], rows, "Episode catalog");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{data.Stats.EpisodeCount} episodes · {data.Stats.TotalMinutes} min · {data.Stats.GuestCount} guests",
            table));
    }
}
