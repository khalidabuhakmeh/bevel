namespace Bevel.Dealer.Data;

/// <summary>Custom grouper turning model years into decade buckets (e.g. 1974 → "1970s").</summary>
public sealed class EraGrouper : IGrouper<int, string>
{
    public IEnumerable<GroupKey<string>> GetGroups(int year)
    {
        var decade = (year / 10) * 10;
        var label = $"{decade}s";
        yield return new GroupKey<string>(label, label, label.ToLowerInvariant());
    }
}

/// <summary>Custom grouper sorting vehicle prices into showroom tiers.</summary>
public sealed class PriceBandGrouper : IGrouper<int, string>
{
    public IEnumerable<GroupKey<string>> GetGroups(int priceDollars)
    {
        if (priceDollars < 35_000)
            yield return new GroupKey<string>("01-under-35k", "Under $35k", "under-35k");
        else if (priceDollars <= 65_000)
            yield return new GroupKey<string>("02-35k-65k", "$35k–$65k", "35k-65k");
        else
            yield return new GroupKey<string>("03-65k-plus", "$65k+", "65k-plus");
    }
}
