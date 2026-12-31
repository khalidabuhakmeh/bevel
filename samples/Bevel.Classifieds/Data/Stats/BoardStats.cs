namespace Bevel.Classifieds.Data;

public sealed record BoardStats(
    int ListingCount,
    int FreeCount,
    int CategoryCount,
    int NeighborhoodCount,
    int AveragePaidPriceDollars);
