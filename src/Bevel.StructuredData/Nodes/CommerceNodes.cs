// Property names mirror schema.org / Google structured-data properties; per-property XML docs are omitted on purpose.
#pragma warning disable CS1591

namespace Bevel.StructuredData;

/// <summary>Which Google result a <see cref="ProductNode"/> is meant for. Never inferred from the presence of offers.</summary>
public enum ProductResultTarget
{
    /// <summary>Product snippet (default): a name plus a review, aggregate rating or offer.</summary>
    ProductSnippet,
    /// <summary>Merchant listing: only for products the site itself sells. Enables the stricter render-time checks.</summary>
    MerchantListing,
}

/// <summary>schema.org <c>ItemAvailability</c> values Google accepts for products (and, for some, event tickets).</summary>
public enum OfferAvailability
{
    BackOrder, Discontinued, InStock, InStoreOnly, LimitedAvailability, OnlineOnly, OutOfStock, PreOrder, PreSale, SoldOut,
}

/// <summary>schema.org <c>OfferItemCondition</c> values; written as <c>NewCondition</c>, <c>RefurbishedCondition</c>, <c>UsedCondition</c>.</summary>
public enum OfferItemCondition { New, Refurbished, Used }

/// <summary>schema.org <c>Brand</c>.</summary>
public sealed record BrandNode : StructuredDataNode
{
    public string? Name { get; init; }
}

/// <summary>schema.org <c>Offer</c> (Product offer or Event ticket offer).</summary>
public sealed record OfferNode : StructuredDataNode
{
    /// <summary>Written as a JSON number with a <c>.</c> decimal point; no currency symbol. 0 is allowed (free).</summary>
    public decimal? Price { get; init; }
    /// <summary>ISO 4217 code, three uppercase letters. Anything else is a BEVEL120 error and the property is omitted.</summary>
    public string? PriceCurrency { get; init; }
    public OfferAvailability? Availability { get; init; }
    public OfferItemCondition? ItemCondition { get; init; }
    public string? Url { get; init; }
    public SchemaDate? PriceValidUntil { get; init; }
    public SchemaDate? ValidFrom { get; init; }
    public SchemaDate? ValidThrough { get; init; }
    /// <summary>Organization or Person, inline or <see cref="NodeRef"/>.</summary>
    public StructuredDataNode? Seller { get; init; }
    /// <summary>Zone used to compute the offset of non-UTC <see cref="DateTime"/> dates.</summary>
    public TimeZoneInfo? TimeZone { get; init; }
}

/// <summary>schema.org <c>AggregateOffer</c>. Allowed for the Product snippet, not for merchant listings.</summary>
public sealed record AggregateOfferNode : StructuredDataNode
{
    public decimal? LowPrice { get; init; }
    public decimal? HighPrice { get; init; }
    public string? PriceCurrency { get; init; }
    public int? OfferCount { get; init; }
}

/// <summary>schema.org <c>Rating</c>.</summary>
public sealed record RatingNode : StructuredDataNode
{
    public decimal? RatingValue { get; init; }
    public decimal? BestRating { get; init; }
    public decimal? WorstRating { get; init; }
}

/// <summary>schema.org <c>AggregateRating</c>.</summary>
public sealed record AggregateRatingNode : StructuredDataNode
{
    public decimal? RatingValue { get; init; }
    public int? RatingCount { get; init; }
    public int? ReviewCount { get; init; }
    public decimal? BestRating { get; init; }
    public decimal? WorstRating { get; init; }
    /// <summary>Required (with a name) when the rating stands alone in the graph rather than nested in a Product.</summary>
    public StructuredDataNode? ItemReviewed { get; init; }
}

/// <summary>schema.org <c>Review</c>. Reviews must be visible on the page and genuine.</summary>
public sealed record ReviewNode : StructuredDataNode
{
    /// <summary>Person or Organization, inline or <see cref="NodeRef"/>.</summary>
    public StructuredDataNode? Author { get; init; }
    public RatingNode? ReviewRating { get; init; }
    /// <summary>Required (with a name) when the review stands alone; omit when nested in a Product.</summary>
    public StructuredDataNode? ItemReviewed { get; init; }
    public string? Name { get; init; }
    public string? ReviewBody { get; init; }
    public SchemaDate? DatePublished { get; init; }
    /// <summary>Zone used to compute the offset of non-UTC <see cref="DateTime"/> dates.</summary>
    public TimeZoneInfo? TimeZone { get; init; }
}

/// <summary>schema.org <c>Product</c> (Product snippet; opt in to merchant listing with <see cref="Target"/>).</summary>
public sealed record ProductNode : StructuredDataNode
{
    public ProductResultTarget Target { get; init; } = ProductResultTarget.ProductSnippet;
    public string? Name { get; init; }
    public IReadOnlyList<string>? Images { get; init; }
    public string? Description { get; init; }
    public string? Sku { get; init; }
    public string? Mpn { get; init; }
    /// <summary>Digits only, length 8, 12, 13 or 14; written as <c>gtin8</c>/<c>gtin12</c>/<c>gtin13</c>/<c>gtin14</c>. Invalid → BEVEL120 and omitted.</summary>
    public string? Gtin { get; init; }
    /// <summary>A <see cref="BrandNode"/> (or Organization / <see cref="NodeRef"/>).</summary>
    public StructuredDataNode? Brand { get; init; }
    public string? Category { get; init; }
    public string? Color { get; init; }
    public string? Size { get; init; }
    public string? Material { get; init; }
    public string? Pattern { get; init; }
    public IReadOnlyList<OfferNode>? Offers { get; init; }
    /// <summary>Written as <c>offers</c> (after <see cref="Offers"/> when both are set). Not allowed for merchant listings.</summary>
    public AggregateOfferNode? AggregateOffer { get; init; }
    public IReadOnlyList<ReviewNode>? Reviews { get; init; }
    public AggregateRatingNode? AggregateRating { get; init; }
    public string? Url { get; init; }
}

/// <summary>schema.org <c>ProductGroup</c>: a set of product variants (size, color, ...). Variants are written as <c>hasVariant</c>.</summary>
public sealed record ProductGroupNode : StructuredDataNode
{
    public required string Name { get; init; }
    public string? Description { get; init; }
    public string? Url { get; init; }
    /// <summary>A <see cref="BrandNode"/> (or Organization / <see cref="NodeRef"/>).</summary>
    public StructuredDataNode? Brand { get; init; }
    /// <summary>Written as <c>productGroupID</c>.</summary>
    public string? ProductGroupId { get; init; }
    /// <summary>Property names such as <c>size</c> or <c>color</c>; short names expand to <c>https://schema.org/size</c>, absolute http(s) URLs are kept.</summary>
    public IReadOnlyList<string>? VariesBy { get; init; }
    public IReadOnlyList<ProductNode>? HasVariant { get; init; }
}
