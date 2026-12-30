namespace Bevel.Podcast.Data;

/// <summary>Aggregates episode, runtime, guest, season, and topic totals after core datasets load.</summary>
[DependsOn("Episodes", "Episodes.Topics", "Guests", "Seasons")]
public sealed class ShowStatsLoader : IBevelDataLoader<ShowStats>
{
    public string Name => "Stats";

    public Task<ShowStats> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var episodes = context.Get<IReadOnlyList<Episode>>("Episodes");
        var topics = context.Get<IReadOnlyList<Group<Episode>>>("Episodes.Topics");
        var guests = context.Get<IReadOnlyList<Guest>>("Guests");
        var seasons = context.Get<IReadOnlyList<Season>>("Seasons");

        var stats = new ShowStats(
            EpisodeCount: episodes.Count,
            TotalMinutes: (int)Math.Round(episodes.Sum(episode => episode.DurationSeconds) / 60.0),
            GuestCount: guests.Count,
            SeasonCount: seasons.Count,
            TopicCount: topics.Count);

        context.Log($"Show stats: {stats.EpisodeCount} episodes, {stats.TotalMinutes} min total.");
        return Task.FromResult(stats);
    }
}
