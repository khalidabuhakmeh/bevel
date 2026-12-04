using System.Globalization;
using System.Text.Json;
using Bevel.StructuredData.Internal;
using Microsoft.Extensions.Logging;

namespace Bevel.StructuredData.Tests;

public class CommerceTests
{
    private sealed class Links : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string Asset(string path) => path;
        public string AbsoluteUrl(string url) => url.StartsWith('/') ? "https://example.com" + url : url;
    }

    private sealed class Capture : ILoggerProvider, ILogger
    {
        public List<string> Lines { get; } = [];
        public ILogger CreateLogger(string c) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel l) => true;
        public void Log<TState>(LogLevel l, EventId e, TState s, Exception? x, Func<TState, Exception?, string> f) => Lines.Add(f(s, x));
    }

    private static readonly ISiteLinks L = new Links();
    private const string Sentinel = "SENTINEL-CONTENT-9137";

    private static string Json(StructuredDataNode n, NodeWriteContext? ctx = null) =>
        JsonLdSerializer.Serialize(NodeWriter.Write(n, ctx ?? new NodeWriteContext(L, false)));

    private static OfferNode GoodOffer => new() { Price = 9.99m, PriceCurrency = "USD", Availability = OfferAvailability.InStock,
        PriceValidUntil = new DateOnly(2099, 1, 1) };

    private static GraphResult Build(StructuredDataNode node, TimeProvider? time = null, bool export = false, ILogger? log = null)
    {
        var ctx = new NodeWriteContext(L, export, log);
        return GraphBuilder.Build([node], new BevelStructuredDataOptions(), ctx, new JsonLdDocumentRules(), time);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    // ---- JSON shapes ----

    [Fact]
    public void ProductExactJson()
    {
        var json = Json(new ProductNode
        {
            Id = "https://e.com/p#product", Name = "Shoe", Images = ["https://e.com/a.png"], Description = "d", Sku = "S1", Mpn = "M1",
            Gtin = "0123456789012", Brand = new BrandNode { Name = "Acme" }, Category = "Shoes", Color = "red", Size = "9", Material = "m", Pattern = "p",
            Offers = [new OfferNode { Price = 10.5m, PriceCurrency = "EUR" }], Url = "https://e.com/p",
        });
        Assert.Equal("""{"@type":"Product","@id":"https://e.com/p#product","name":"Shoe","image":"https://e.com/a.png","description":"d","sku":"S1","mpn":"M1","gtin13":"0123456789012","brand":{"@type":"Brand","name":"Acme"},"category":"Shoes","color":"red","size":"9","material":"m","pattern":"p","offers":{"@type":"Offer","price":10.5,"priceCurrency":"EUR"},"url":"https://e.com/p"}""", json);
    }

    [Fact]
    public void OfferExactJson()
    {
        var json = Json(new OfferNode
        {
            Price = 0m, PriceCurrency = "USD", Availability = OfferAvailability.PreOrder, ItemCondition = OfferItemCondition.Refurbished,
            Url = "https://e.com/buy", PriceValidUntil = new DateOnly(2030, 12, 31), ValidFrom = new DateTimeOffset(2030, 1, 1, 9, 0, 0, TimeSpan.FromHours(2)),
            ValidThrough = new DateTime(2030, 6, 1, 0, 0, 0, DateTimeKind.Utc), Seller = new NodeRef("https://e.com/#organization"),
        });
        Assert.Equal("""{"@type":"Offer","price":0,"priceCurrency":"USD","availability":"https://schema.org/PreOrder","itemCondition":"https://schema.org/RefurbishedCondition","url":"https://e.com/buy","priceValidUntil":"2030-12-31","validFrom":"2030-01-01T09:00:00\u002B02:00","validThrough":"2030-06-01T00:00:00Z","seller":{"@id":"https://e.com/#organization"}}""", json);
    }

    [Fact]
    public void AggregateOfferAndRatingsAndReviewExactJson()
    {
        Assert.Equal("""{"@type":"AggregateOffer","lowPrice":1,"highPrice":20.25,"priceCurrency":"USD","offerCount":3}""",
            Json(new AggregateOfferNode { LowPrice = 1m, HighPrice = 20.25m, PriceCurrency = "USD", OfferCount = 3 }));
        Assert.Equal("""{"@type":"Rating","ratingValue":4.5,"bestRating":5,"worstRating":1}""",
            Json(new RatingNode { RatingValue = 4.5m, BestRating = 5, WorstRating = 1 }));
        Assert.Equal("""{"@type":"AggregateRating","ratingValue":4.2,"ratingCount":10,"reviewCount":7,"bestRating":5,"worstRating":1,"itemReviewed":{"@id":"https://e.com/p#product"}}""",
            Json(new AggregateRatingNode { RatingValue = 4.2m, RatingCount = 10, ReviewCount = 7, BestRating = 5, WorstRating = 1, ItemReviewed = new NodeRef("https://e.com/p#product") }));
        Assert.Equal("""{"@type":"Review","author":{"@type":"Person","name":"Jo"},"reviewRating":{"@type":"Rating","ratingValue":5},"name":"Great","reviewBody":"Loved it","datePublished":"2026-01-02"}""",
            Json(new ReviewNode { Author = new PersonNode { Name = "Jo" }, ReviewRating = new RatingNode { RatingValue = 5 }, Name = "Great", ReviewBody = "Loved it", DatePublished = new DateOnly(2026, 1, 2) }));
        Assert.Equal("""{"@type":"Brand","name":"B"}""", Json(new BrandNode { Name = "B" }));
    }

    [Fact]
    public void ProductWithBothOffersAndAggregateWritesList()
    {
        var json = Json(new ProductNode { Name = "n", Offers = [new OfferNode { Price = 1 }], AggregateOffer = new AggregateOfferNode { LowPrice = 1 } });
        Assert.Contains("\"offers\":[{\"@type\":\"Offer\",\"price\":1},{\"@type\":\"AggregateOffer\",\"lowPrice\":1}]", json);
    }

    [Fact]
    public void EventWritesOffers()
    {
        Assert.Contains("\"offers\":{\"@type\":\"Offer\",\"price\":5}", Json(new EventNode { Name = "e", Offers = [new OfferNode { Price = 5 }] }));
    }

    [Fact]
    public void ProductIdHelper() => Assert.Equal("https://example.com/p/a#product", StructuredDataIds.Product(L, "/p/a"));

    [Fact]
    public void PricesAreInvariantNumbers()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var json = Json(new OfferNode { Price = 1234567.8m, PriceCurrency = "USD" });
            Assert.Contains("\"price\":1234567.8,", json);
            Assert.DoesNotContain("E", json.Replace("\"Offer\"", ""));
            Assert.Contains("\"price\":0.00001", Json(new OfferNode { Price = 0.00001m }));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Theory]
    [InlineData("usd")] [InlineData("US")] [InlineData("USDD")] [InlineData("U$D")] [InlineData("€")]
    public void InvalidCurrencyIsErrorAndOmitted(string cur)
    {
        var ctx = new NodeWriteContext(L, false);
        var json = Json(new OfferNode { Price = 1, PriceCurrency = cur }, ctx);
        Assert.DoesNotContain("priceCurrency", json);
        var issue = Assert.Single(ctx.Diagnostics);
        Assert.Equal("BEVEL120", issue.Code);
        Assert.True(issue.IsError);
        Assert.DoesNotContain(cur, issue.Message);
        Assert.Throws<BevelStructuredDataException>(() => Json(new OfferNode { PriceCurrency = cur }, new NodeWriteContext(L, true)));
    }

    [Theory]
    [InlineData("12345678", "gtin8")] [InlineData("123456789012", "gtin12")] [InlineData("1234567890123", "gtin13")] [InlineData("12345678901234", "gtin14")]
    public void GtinPropertyBySpecificLength(string gtin, string prop) =>
        Assert.Contains($"\"{prop}\":\"{gtin}\"", Json(new ProductNode { Gtin = gtin }));

    [Theory]
    [InlineData("1234567")] [InlineData("123456789")] [InlineData("12345678a")] [InlineData("1234 5678")] [InlineData("123456789012345")]
    public void InvalidGtinIsErrorAndOmitted(string gtin)
    {
        var ctx = new NodeWriteContext(L, false);
        var json = Json(new ProductNode { Gtin = gtin }, ctx);
        Assert.DoesNotContain("gtin", json);
        var issue = Assert.Single(ctx.Diagnostics);
        Assert.Equal("BEVEL120", issue.Code);
        Assert.DoesNotContain(gtin, issue.Message);
    }

    [Fact]
    public void EnumsSerializeToSchemaOrgUrls()
    {
        foreach (var a in Enum.GetValues<OfferAvailability>())
            Assert.Contains($"\"availability\":\"https://schema.org/{a}\"", Json(new OfferNode { Availability = a }));
        Assert.Contains("https://schema.org/NewCondition", Json(new OfferNode { ItemCondition = OfferItemCondition.New }));
        Assert.Contains("https://schema.org/UsedCondition", Json(new OfferNode { ItemCondition = OfferItemCondition.Used }));
        Assert.Contains("https://schema.org/RefurbishedCondition", Json(new OfferNode { ItemCondition = OfferItemCondition.Refurbished }));
    }

    // ---- JSON rules ----

    private static List<StructuredDataIssue> Rules(StructuredDataNode node)
    {
        var d = NodeWriter.Write(node, new NodeWriteContext(L, false));
        using var doc = JsonDocument.Parse(JsonLdSerializer.Serialize(d));
        return new JsonLdDocumentRules().Check(doc.RootElement).ToList();
    }

    private static bool Has(List<StructuredDataIssue> l, string code, string needle) => l.Any(i => i.Code == code && i.Message.Contains(needle));

    private static ProductNode Product => new() { Id = "https://e.com/p#product", Name = "P", Offers = [GoodOffer] };

    [Fact]
    public void CompleteProductSnippetIsClean()
    {
        Assert.Empty(Rules(Product));
        Assert.Empty(Rules(new ProductNode { Name = "P", AggregateOffer = new AggregateOfferNode { LowPrice = 1, HighPrice = 2, PriceCurrency = "USD", OfferCount = 2 } }));
        Assert.Empty(Rules(new ProductNode { Name = "P", AggregateRating = new AggregateRatingNode { RatingValue = 4, ReviewCount = 2, BestRating = 5, WorstRating = 1 } }));
    }

    [Fact]
    public void ProductErrors()
    {
        Assert.True(Has(Rules(Product with { Name = null }), "BEVEL120", "missing required property 'name'"));
        var none = Rules(new ProductNode { Name = "P" });
        Assert.True(Has(none, "BEVEL120", "at least one of 'review', 'aggregateRating' or 'offers'"));
        Assert.All(none, i => Assert.StartsWith("https://developers.google.com/", i.DocUrl));
        Assert.Contains("#product", none[0].NodeId ?? "#product");
    }

    [Fact]
    public void OfferRules()
    {
        var bare = Rules(Product with { Offers = [new OfferNode()] });
        Assert.True(Has(bare, "BEVEL120", "missing required property 'price'"));
        foreach (var p in new[] { "priceCurrency", "availability", "priceValidUntil" })
            Assert.True(Has(bare, "BEVEL121", $"missing recommended property '{p}'"), p);
        Assert.DoesNotContain(Rules(Product with { Offers = [GoodOffer with { Price = 0m }] }), i => i.IsError); // free is fine
        var viaSpec = Product with { Offers = [new OfferNode { Extra = new Dictionary<string, object?> { ["priceSpecification"] = new Dictionary<string, object?> { ["price"] = 3 } } }] };
        Assert.False(Has(Rules(viaSpec), "BEVEL120", "'price'"));
    }

    [Fact]
    public void AggregateOfferRules()
    {
        var r = Rules(new ProductNode { Name = "P", AggregateOffer = new AggregateOfferNode() });
        Assert.True(Has(r, "BEVEL120", "missing required property 'lowPrice'"));
        Assert.True(Has(r, "BEVEL120", "missing required property 'priceCurrency'"));
        Assert.True(Has(r, "BEVEL121", "'highPrice'"));
        Assert.True(Has(r, "BEVEL121", "'offerCount'"));
    }

    private static ReviewNode GoodReview => new() { Author = new PersonNode { Name = "Jo" }, ReviewRating = new RatingNode { RatingValue = 4, BestRating = 5, WorstRating = 1 },
        DatePublished = new DateOnly(2026, 1, 1) };

    [Fact]
    public void NestedReviewRules()
    {
        Assert.Empty(Rules(new ProductNode { Name = "P", Reviews = [GoodReview] }));
        var r = Rules(new ProductNode { Name = "P", Reviews = [new ReviewNode()] });
        Assert.True(Has(r, "BEVEL120", "'author'"));
        Assert.True(Has(r, "BEVEL120", "reviewRating.ratingValue"));
        Assert.True(Has(r, "BEVEL121", "datePublished"));
        Assert.True(Has(Rules(new ProductNode { Reviews = [GoodReview] }), "BEVEL120", "must have a 'name'"));
        var noBest = Rules(new ProductNode { Name = "P", Reviews = [GoodReview with { ReviewRating = new RatingNode { RatingValue = 4 } }] });
        Assert.True(Has(noBest, "BEVEL121", "bestRating"));
        Assert.True(Has(noBest, "BEVEL121", "worstRating"));
    }

    [Fact]
    public void StandaloneReviewAndAggregateRatingRules()
    {
        var item = new ProductNode { Name = "Thing" };
        Assert.Empty(Rules(GoodReview with { ItemReviewed = item }));
        Assert.True(Has(Rules(GoodReview), "BEVEL120", "itemReviewed"));
        Assert.True(Has(Rules(GoodReview with { ItemReviewed = new ProductNode() }), "BEVEL120", "itemReviewed"));
        var ar = new AggregateRatingNode { RatingValue = 4, ReviewCount = 1, BestRating = 5, WorstRating = 1, ItemReviewed = item };
        Assert.Empty(Rules(ar));
        Assert.True(Has(Rules(ar with { ItemReviewed = null }), "BEVEL120", "itemReviewed"));
        Assert.True(Has(Rules(ar with { ReviewCount = null }), "BEVEL120", "'ratingCount' or 'reviewCount'"));
        Assert.True(Has(Rules(ar with { RatingValue = null }), "BEVEL120", "'ratingValue'"));
        Assert.True(Has(Rules(ar with { BestRating = null, WorstRating = null }), "BEVEL121", "bestRating"));
        Assert.False(Has(Rules(ar with { ReviewCount = null, RatingCount = 3 }), "BEVEL120", "ratingCount"));
    }

    [Fact]
    public void LongAuthorNameWarns()
    {
        var r = Rules(new ProductNode { Name = "P", Reviews = [GoodReview with { Author = new PersonNode { Name = new string('a', 100) } }] });
        Assert.True(Has(r, "BEVEL121", "under 100 characters"));
        Assert.DoesNotContain(r, i => i.IsError);
        Assert.False(Has(Rules(new ProductNode { Name = "P", Reviews = [GoodReview with { Author = new PersonNode { Name = new string('a', 99) } }] }), "BEVEL121", "100"));
    }

    private static EventNode Ev(params OfferNode[] offers) => new()
    {
        Id = "https://e.com/#ev", Name = "E", StartDate = new DateOnly(2030, 1, 1), Location = new PlaceNode { Name = "V", AddressText = "a" },
        Description = "d", EndDate = new DateOnly(2030, 1, 2), Status = EventStatus.Scheduled, Images = ["https://e.com/i.png"],
        Organizer = new OrganizationNode { Name = "o" }, Performers = [new PersonNode { Name = "p" }], Offers = offers,
    };

    [Fact]
    public void EventOfferRules()
    {
        var full = new OfferNode { Price = 0, PriceCurrency = "USD", Availability = OfferAvailability.InStock, Url = "https://e.com/t" };
        Assert.Empty(Rules(Ev(full)));
        var r = Rules(Ev(new OfferNode()));
        Assert.DoesNotContain(r, i => i.IsError);
        foreach (var p in new[] { "price", "priceCurrency", "availability", "url" })
            Assert.True(Has(r, "BEVEL121", $"offers[0] is missing recommended property '{p}'"), p);
        // not yet on sale: validFrom replaces availability
        var future = Rules(Ev(full with { Availability = null, ValidFrom = new DateOnly(2029, 1, 1) }));
        Assert.Empty(future);
        Assert.True(Has(Rules(Ev(full with { Availability = OfferAvailability.OutOfStock })), "BEVEL121", "InStock, SoldOut or PreOrder"));
        Assert.Empty(Rules(Ev(full with { Availability = OfferAvailability.SoldOut })));
    }

    [Fact]
    public void EventOffersSatisfyOffersRecommendation()
    {
        Assert.True(Has(Rules(Ev() with { Offers = null }), "BEVEL121", "'offers'"));
        Assert.False(Has(Rules(Ev(new OfferNode { Price = 1, PriceCurrency = "USD", Availability = OfferAvailability.InStock, Url = "https://e.com/t" })), "BEVEL121", "'offers'"));
    }

    // ---- merchant listing (render time) ----

    private static ProductNode Merchant => new()
    {
        Id = "https://e.com/p#product", Target = ProductResultTarget.MerchantListing, Name = "P", Images = ["https://e.com/i.png"], Description = "d",
        Brand = new BrandNode { Name = "B" }, Sku = "S", Offers = [GoodOffer with { ItemCondition = OfferItemCondition.New, Url = "https://e.com/p" }],
        Extra = new Dictionary<string, object?> { ["shippingDetails"] = new Dictionary<string, object?> { ["@type"] = "OfferShippingDetails" }, ["hasMerchantReturnPolicy"] = new Dictionary<string, object?> { ["@type"] = "MerchantReturnPolicy" } },
    };

    private static readonly FixedTime Now = new(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public void CompleteMerchantListingIsClean() => Assert.Empty(Build(Merchant, Now).Issues);

    [Fact]
    public void MerchantSkuWithWhitespaceWarnsWithoutLoggingTheValue()
    {
        var i = Build(Merchant with { Sku = "SKU SECRET-VALUE" }, Now).Issues;
        var w = Assert.Single(i, x => x.Property == "sku");
        Assert.False(w.IsError);
        Assert.Equal("BEVEL121", w.Code);
        Assert.DoesNotContain("SECRET-VALUE", w.Message);
    }

    [Fact]
    public void MerchantRulesNotAppliedToSnippetTarget()
    {
        var snippet = Merchant with { Target = ProductResultTarget.ProductSnippet, Images = null, Offers = [GoodOffer with { Price = 0 }] };
        Assert.Empty(Build(snippet, Now).Issues);
    }

    [Fact]
    public void MerchantErrors()
    {
        var i = Build(Merchant with { Name = null, Images = null, Offers = null }, Now).Issues;
        Assert.Contains(i, x => x.IsError && x.Message.Contains("'name'"));
        Assert.Contains(i, x => x.IsError && x.Message.Contains("'image'"));
        Assert.Contains(i, x => x.IsError && x.Message.Contains("at least one Offer"));
        Assert.All(i.Where(x => x.IsError), x => Assert.Equal("BEVEL120", x.Code));
        Assert.All(i.Where(x => x.NodeType!.Contains("merchant")), x => Assert.Contains("merchant-listing", x.DocUrl));

        var zero = Build(Merchant with { Offers = [GoodOffer with { Price = 0 }] }, Now).Issues;
        Assert.Contains(zero, x => x.IsError && x.Message.Contains("greater than 0"));
        var agg = Build(Merchant with { Offers = null, AggregateOffer = new AggregateOfferNode { LowPrice = 1, PriceCurrency = "USD" } }, Now).Issues;
        Assert.Contains(agg, x => x.IsError && x.Message.Contains("AggregateOffer is not allowed"));
        var noCur = Build(Merchant with { Offers = [new OfferNode { Price = 5 }] }, Now).Issues;
        Assert.Contains(noCur, x => x.IsError && x.Message.Contains("'priceCurrency'"));
        var noPrice = Build(Merchant with { Offers = [new OfferNode { PriceCurrency = "USD" }] }, Now).Issues;
        Assert.Contains(noPrice, x => x.IsError && x.Message.Contains("'price'"));
    }

    [Fact]
    public void MerchantWarnings()
    {
        var w = Build(Merchant with { Description = null, Brand = null, Sku = null, Extra = null,
            Offers = [new OfferNode { Price = 5, PriceCurrency = "USD" }] }, Now).Issues;
        Assert.DoesNotContain(w, x => x.IsError);
        Assert.All(w, x => Assert.Equal("BEVEL121", x.Code));
        foreach (var p in new[] { "'description'", "'brand.name'", "'gtin', 'mpn' or 'sku'", "'shippingDetails'", "'hasMerchantReturnPolicy'", "'availability'", "'itemCondition'", "'url'", "'priceValidUntil'" })
            Assert.Contains(w, x => x.Message.Contains(p));
        Assert.DoesNotContain(Build(Merchant with { Sku = null, Gtin = "12345678" }, Now).Issues, x => x.Message.Contains("gtin"));
        Assert.DoesNotContain(Build(Merchant with { Sku = null, Mpn = "m" }, Now).Issues, x => x.Message.Contains("gtin"));
    }

    [Fact]
    public void ExpiredPriceValidUntilWarns()
    {
        var expired = Merchant with { Offers = [GoodOffer with { PriceValidUntil = new DateOnly(2026, 12, 2), ItemCondition = OfferItemCondition.New, Url = "https://e.com/p" }] };
        var i = Build(expired, Now).Issues;
        var w = Assert.Single(i);
        Assert.Equal("BEVEL121", w.Code);
        Assert.Contains("expired", w.Message);
        Assert.Empty(Build(expired with { Offers = [expired.Offers![0] with { PriceValidUntil = new DateOnly(2026, 12, 3) }] }, Now).Issues);
    }

    [Fact]
    public void MerchantErrorFailsExportButWarningDoesNot()
    {
        Assert.Throws<BevelStructuredDataException>(() => Build(Merchant with { Images = null }, Now, export: true));
        var ok = Build(Merchant with { Description = null }, Now, export: true);
        Assert.Contains(ok.Issues, x => !x.IsError);
    }

    [Fact]
    public void OffersNeverImplyMerchantListing()
    {
        // default target: zero price and missing image are fine for a snippet
        var i = Build(new ProductNode { Name = "P", Offers = [GoodOffer with { Price = 0 }] }, Now).Issues;
        Assert.DoesNotContain(i, x => x.DocUrl?.Contains("merchant") == true);
    }

    // ---- adversarial / leak ----

    [Fact]
    public void AdversarialStringsAreEscapedAndRoundTrip()
    {
        const string evil = "</script><img src=x onerror=alert(1)>&\u2028\"\\";
        var node = new ProductNode
        {
            Name = evil, Description = evil, Sku = evil, Mpn = evil, Category = evil, Color = evil, Size = evil, Material = evil, Pattern = evil,
            Brand = new BrandNode { Name = evil },
            Reviews = [new ReviewNode { Name = evil, ReviewBody = evil, Author = new PersonNode { Name = evil }, ReviewRating = new RatingNode { RatingValue = 1 } }],
        };
        var json = JsonLdSerializer.Serialize(NodeWriter.Write(node, new NodeWriteContext(L, false)));
        Assert.DoesNotContain("<", json);
        Assert.DoesNotContain(">", json);
        Assert.DoesNotContain("\u2028", json);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(evil, doc.RootElement.GetProperty("name").GetString());
        Assert.Equal(evil, doc.RootElement.GetProperty("brand").GetProperty("name").GetString());
        var rev = doc.RootElement.GetProperty("review");
        Assert.Equal(evil, rev.GetProperty("reviewBody").GetString());
        Assert.Equal(evil, rev.GetProperty("author").GetProperty("name").GetString());
    }

    [Fact]
    public void LogsAndMessagesNeverContainContentValues()
    {
        var cap = new Capture();
        var bad = new ProductNode
        {
            Target = ProductResultTarget.MerchantListing, Id = "https://e.com/p#product", Name = Sentinel, Description = Sentinel, Sku = Sentinel, Gtin = Sentinel,
            Brand = new BrandNode { Name = Sentinel },
            Offers = [new OfferNode { Price = 0, PriceCurrency = Sentinel }],
            Reviews = [new ReviewNode { ReviewBody = Sentinel, Author = new PersonNode { Name = new string('x', 120) + Sentinel }, ReviewRating = new RatingNode { RatingValue = 3 } }],
        };
        var r = Build(bad, Now, log: cap);
        Assert.NotEmpty(r.Issues);
        Assert.NotEmpty(cap.Lines);
        Assert.All(cap.Lines, l => Assert.DoesNotContain(Sentinel, l));
        Assert.All(r.Issues, i => Assert.DoesNotContain(Sentinel, i.Message));
        var rules = Rules(bad);
        Assert.All(rules, i => Assert.DoesNotContain(Sentinel, i.Message));
    }
}
