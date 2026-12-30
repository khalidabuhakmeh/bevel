namespace Bevel.Band.Data;

public sealed record BandStats(int ReleaseCount, int UpcomingShows, int TotalTracks, int SoldOutShows);

/// <summary>Computes release, track, and tour counts after Releases and Tour load.</summary>
[DependsOn("Releases", "Tour")]
public sealed class BandStatsLoader : IBevelDataLoader<BandStats>
{
    public string Name => "Stats";

    public Task<BandStats> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var releases = context.Get<IReadOnlyList<Release>>("Releases");
        var tour = context.Get<IReadOnlyList<TourShow>>("Tour");
        return Task.FromResult(new BandStats(
            ReleaseCount: releases.Count,
            UpcomingShows: tour.Count,
            TotalTracks: releases.Sum(release => release.Tracks.Count),
            SoldOutShows: tour.Count(show => show.Status.Equals("Sold Out", StringComparison.OrdinalIgnoreCase))));
    }
}
