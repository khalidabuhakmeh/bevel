namespace Bevel.Classifieds.Data;

/// <summary>Calculates active, free, and average paid-price board metrics after core datasets load.</summary>
[DependsOn("Listings", "Categories", "Neighborhoods")]
public sealed class BoardStatsLoader : IBevelDataLoader<BoardStats>
{
    public string Name => "Stats";

    public Task<BoardStats> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var listings = context.Get<IReadOnlyList<Listing>>("Listings");
        var categories = context.Get<IReadOnlyList<ListingCategory>>("Categories");
        var neighborhoods = context.Get<IReadOnlyList<Neighborhood>>("Neighborhoods");
        var paidListings = listings.Where(listing => !listing.IsFree).ToList();

        return Task.FromResult(new BoardStats(
            ListingCount: listings.Count,
            FreeCount: listings.Count(listing => listing.IsFree),
            CategoryCount: categories.Count,
            NeighborhoodCount: neighborhoods.Count,
            AveragePaidPriceDollars: paidListings.Count > 0 ? (int)Math.Round(paidListings.Average(listing => listing.PriceDollars)) : 0));
    }
}
