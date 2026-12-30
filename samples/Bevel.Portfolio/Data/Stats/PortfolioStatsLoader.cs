namespace Bevel.Portfolio.Data;

/// <summary>Summarizes catalog, availability, exhibition, and series counts after core datasets load.</summary>
[DependsOn("Works", "Series", "Exhibitions")]
public sealed class PortfolioStatsLoader : IBevelDataLoader<PortfolioStats>
{
    public string Name => "Stats";

    public Task<PortfolioStats> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var works = context.Get<IReadOnlyList<Artwork>>("Works");
        var series = context.Get<IReadOnlyList<ArtSeries>>("Series");
        var exhibitions = context.Get<IReadOnlyList<Exhibition>>("Exhibitions");
        var stats = new PortfolioStats(
            TotalWorks: works.Count,
            AvailableWorks: works.Count(artwork => artwork.Available),
            SeriesCount: series.Count,
            ExhibitionCount: exhibitions.Count,
            MediumCount: works.Select(artwork => artwork.Medium).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        return Task.FromResult(stats);
    }
}
