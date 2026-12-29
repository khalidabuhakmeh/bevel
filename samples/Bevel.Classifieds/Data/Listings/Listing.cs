using Bevel.Markdown;

namespace Bevel.Classifieds.Data;

[DataSource("Listings", "./*.md", OrderBy = "PostedDate desc, PriceDollars asc")]
[Process<ValidateListing>]
public sealed record Listing(
    [Unique(IgnoreCase = true)] string Slug,
    [Unique(IgnoreCase = true)] string ListingId,
    string Title,
    [Reference("Categories", Key = "Slug")] ListingCategory Category,
    [Reference("Neighborhoods", Key = "Slug")] Neighborhood Neighborhood,
    [GroupBy<ListingPriceBandGrouper>("PriceBands", OrderBy = "Value asc")] int PriceDollars,
    [GroupByFlag("Pricing", "Free", "ForSale")] bool IsFree,
    string Condition,
    string SellerAlias,
    string ContactEmail,
    DateOnly PostedDate,
    string Summary,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "")
{
    public string Image => $"/img/listings/{Slug}.jpg";
    public string CardBackground => $"img/listings/{Slug}.jpg";
    public string PriceDisplay => IsFree || PriceDollars == 0 ? "FREE" : $"${PriceDollars:N0}";
}
