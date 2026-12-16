namespace Bevel.StructuredData.Internal;

/// <summary>
///     Data-driven Google structured data guidance. Source: .weave/research/structured-data-findings.md, checked
///     <see cref="CheckedOn"/>. Refreshing guidance should be an edit to <see cref="Types"/>. Structural rules that cannot be
///     expressed as property lists (breadcrumb items, Event location, ProfilePage mainEntity) live in JsonLdDocumentRules.
/// </summary>
internal static class GoogleGuidance
{
    public const string CheckedOn = "2026-12-03";

    /// <param name="Key">Display name used in messages.</param>
    /// <param name="Names">schema.org @type values this entry applies to.</param>
    /// <param name="Required">Properties whose absence is an error (BEVEL120).</param>
    /// <param name="Recommended">Properties whose absence is a warning (BEVEL121).</param>
    /// <param name="DocUrl">Google documentation page.</param>
    /// <param name="GoogleType">False when Google does not define rich results for the type (tolerated only).</param>
    internal sealed record TypeGuidance(
        string Key, string[] Names, string[] Required, string[] Recommended, string DocUrl, bool GoogleType = true);

    public static readonly TypeGuidance Article = new("Article",
        ["Article", "BlogPosting", "NewsArticle"], [],
        ["headline", "author", "datePublished", "dateModified", "image"],
        "https://developers.google.com/search/docs/appearance/structured-data/article");

    // Not a Google Article type: recommended checks only, borrowed from Article.
    public static readonly TypeGuidance TechArticle = new("TechArticle",
        ["TechArticle"], [], Article.Recommended, Article.DocUrl, GoogleType: false);

    public static readonly TypeGuidance BreadcrumbList = new("BreadcrumbList",
        ["BreadcrumbList"], ["itemListElement"], [],
        "https://developers.google.com/search/docs/appearance/structured-data/breadcrumb");

    public static readonly TypeGuidance Event = new("Event",
        ["Event"], ["name", "startDate", "location"],
        ["description", "endDate", "eventStatus", "image", "offers", "organizer", "performer"],
        "https://developers.google.com/search/docs/appearance/structured-data/event");

    public static readonly TypeGuidance Organization = new("Organization",
        ["Organization"], [], ["name", "logo"],
        "https://developers.google.com/search/docs/appearance/structured-data/organization");

    public static readonly TypeGuidance WebSite = new("WebSite",
        ["WebSite"], ["name", "url"], [],
        "https://developers.google.com/search/docs/appearance/site-names");

    public static readonly TypeGuidance ProfilePage = new("ProfilePage",
        ["ProfilePage"], ["mainEntity"], [],
        "https://developers.google.com/search/docs/appearance/structured-data/profile-page");

    private const string Docs = "https://developers.google.com/search/docs/appearance/structured-data/";

    // Product snippet. Required "review/aggregateRating/offers" is a one-of, checked structurally.
    public static readonly TypeGuidance Product = new("Product", ["Product"], ["name"], [], Docs + "product-snippet");

    public static readonly TypeGuidance ProductGroup = new("ProductGroup", ["ProductGroup"], ["name"],
        ["hasVariant", "productGroupID", "variesBy"], Docs + "product-variants");

    // Nested in Product (price may also come from priceSpecification.price).
    public static readonly TypeGuidance ProductOffer = new("Offer", [], ["price"], ["priceCurrency", "availability", "priceValidUntil"], Docs + "product-snippet");

    public static readonly TypeGuidance AggregateOffer = new("AggregateOffer", ["AggregateOffer"], ["lowPrice", "priceCurrency"], ["highPrice", "offerCount"], Docs + "product-snippet");

    // Event ticket offer: warnings only. Availability/validFrom/url relationships are structural.
    public static readonly TypeGuidance EventOffer = new("Offer", [], [], ["price", "priceCurrency", "availability", "url"], Docs + "event");

    // Review snippet. itemReviewed (+name) is required for standalone nodes only; checked structurally.
    public static readonly TypeGuidance Review = new("Review", ["Review"], ["author"], ["datePublished"], Docs + "review-snippet");

    public static readonly TypeGuidance AggregateRating = new("AggregateRating", ["AggregateRating"], ["ratingValue"], ["bestRating", "worstRating"], Docs + "review-snippet");

    // Merchant listing: render-time only, for ProductNode.Target == MerchantListing. Nested Offer rules are in the checker.
    public static readonly TypeGuidance MerchantListing = new("Product (merchant listing)", [], ["name", "image", "offers"],
        ["description", "brand.name", "gtin/mpn/sku", "shippingDetails", "hasMerchantReturnPolicy"], Docs + "merchant-listing");

    public static readonly TypeGuidance MerchantOffer = new("Offer (merchant listing)", [], ["price", "priceCurrency"],
        ["availability", "itemCondition", "url", "priceValidUntil"], Docs + "merchant-listing");

    public static readonly TypeGuidance[] Types =
        [Article, TechArticle, BreadcrumbList, Event, Organization, WebSite, ProfilePage, Product, ProductGroup, AggregateOffer, Review, AggregateRating];
}
