namespace Bevel.Classifieds.Data;

/// <summary>Groups listings into free and price-range buckets with sort-friendly keys.</summary>
public sealed class ListingPriceBandGrouper : IGrouper<int, string>
{
    public IEnumerable<GroupKey<string>> GetGroups(int priceDollars)
    {
        if (priceDollars == 0)
            yield return new GroupKey<string>("01-free", "Free", "free");
        else if (priceDollars <= 150)
            yield return new GroupKey<string>("02-under-150", "$1–$150", "under-150");
        else if (priceDollars <= 250)
            yield return new GroupKey<string>("03-150-250", "$151–$250", "150-250");
        else
            yield return new GroupKey<string>("04-over-250", "Over $250", "over-250");
    }
}
