namespace Bevel.Classifieds.Data;

[DependsOn("Listings", "Categories", "Neighborhoods")]
public sealed class BoardStatsLoader : IBevelDataLoader<BoardStats>
{
    public string Name => "Stats";

    public Task<BoardStats> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var listings = context.Get<IReadOnlyList<Listing>>("Listings");
        var categories = context.Get<IReadOnlyList<ListingCategory>>("Categories");
        var neighborhoods = context.Get<IReadOnlyList<Neighborhood>>("Neighborhoods");
        var paid = listings.Where(l => !l.IsFree).ToList();

        return Task.FromResult(new BoardStats(
            ListingCount: listings.Count,
            FreeCount: listings.Count(l => l.IsFree),
            CategoryCount: categories.Count,
            NeighborhoodCount: neighborhoods.Count,
            AveragePaidPriceDollars: paid.Count > 0 ? (int)Math.Round(paid.Average(l => l.PriceDollars)) : 0));
    }
}
