namespace Bevel.StructuredData.Internal;

/// <summary>Turns nodes into ordered dictionaries (<c>@type</c>, <c>@id</c> first) with nulls and empty collections omitted.</summary>
internal static class NodeWriter
{
    private const string Schema = "https://schema.org/";

    public static Dictionary<string, object?> Write(StructuredDataNode node, NodeWriteContext ctx)
    {
        ArgumentNullException.ThrowIfNull(node);
        var d = new Dictionary<string, object?>();
        switch (node)
        {
            case NodeRef r:
                Id(d, ctx, r.Id);
                return d; // a reference carries only @id
            case WebSiteNode n:
                Start(d, ctx, "WebSite", n);
                Put(d, "name", n.Name);
                Put(d, "alternateName", n.AlternateName);
                Put(d, "description", n.Description);
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "inLanguage", n.InLanguage);
                Put(d, "publisher", Child(n.Publisher, ctx));
                break;
            case OrganizationNode n:
                Start(d, ctx, "Organization", n);
                Put(d, "name", n.Name);
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "logo", Url(ctx, n.Logo, "logo"));
                Put(d, "sameAs", Urls(ctx, n.SameAs, "sameAs"));
                break;
            case PersonNode n:
                Start(d, ctx, "Person", n);
                Put(d, "name", n.Name);
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "image", Url(ctx, n.Image, "image"));
                Put(d, "sameAs", Urls(ctx, n.SameAs, "sameAs"));
                Put(d, "jobTitle", n.JobTitle);
                Put(d, "description", n.Description);
                break;
            case ProfilePageNode n:
                Start(d, ctx, "ProfilePage", n);
                Put(d, "name", n.Name);
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "dateCreated", DateFormatter.Format(n.DateCreated, n.TimeZone, ctx, "dateCreated"));
                Put(d, "dateModified", DateFormatter.Format(n.DateModified, n.TimeZone, ctx, "dateModified"));
                Put(d, "mainEntity", Child(n.MainEntity, ctx));
                break;
            case ArticleNode n:
                Start(d, ctx, n.Type.ToString(), n);
                Put(d, "headline", n.Headline);
                Put(d, "description", n.Description);
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "image", Urls(ctx, n.Images, "image"));
                Put(d, "datePublished", DateFormatter.Format(n.DatePublished, n.TimeZone, ctx, "datePublished"));
                Put(d, "dateModified", DateFormatter.Format(n.DateModified, n.TimeZone, ctx, "dateModified"));
                Put(d, "author", Children(n.Authors, ctx));
                Put(d, "publisher", Child(n.Publisher, ctx));
                Put(d, "keywords", n.Keywords is { Count: > 0 } k ? string.Join(", ", k) : null);
                Put(d, "wordCount", n.WordCount);
                Put(d, "inLanguage", n.InLanguage);
                Put(d, "isPartOf", Child(n.IsPartOf, ctx));
                break;
            case BreadcrumbNode n:
                Start(d, ctx, "BreadcrumbList", n);
                if (n.Items is { Count: > 0 })
                {
                    var list = new List<object?>();
                    for (var i = 0; i < n.Items.Count; i++)
                    {
                        var item = new Dictionary<string, object?> { ["@type"] = "ListItem", ["position"] = i + 1 };
                        Put(item, "name", n.Items[i].Name);
                        Put(item, "item", Url(ctx, n.Items[i].Url, "item"));
                        list.Add(item);
                    }

                    d["itemListElement"] = list;
                }

                break;
            case PostalAddressNode n:
                Start(d, ctx, "PostalAddress", n);
                Put(d, "streetAddress", n.StreetAddress);
                Put(d, "addressLocality", n.AddressLocality);
                Put(d, "addressRegion", n.AddressRegion);
                Put(d, "postalCode", n.PostalCode);
                Put(d, "addressCountry", n.AddressCountry);
                break;
            case PlaceNode n:
                Start(d, ctx, "Place", n);
                Put(d, "name", n.Name);
                Put(d, "address", n.Address is null ? n.AddressText : Write(n.Address, ctx));
                Put(d, "url", Url(ctx, n.Url, "url"));
                break;
            case EventNode n:
                Start(d, ctx, "Event", n);
                Put(d, "name", n.Name);
                Put(d, "startDate", DateFormatter.Format(n.StartDate, n.TimeZone, ctx, "startDate"));
                Put(d, "endDate", DateFormatter.Format(n.EndDate, n.TimeZone, ctx, "endDate"));
                Put(d, "eventAttendanceMode", Schema + n.AttendanceMode switch
                {
                    EventAttendanceMode.Online => "OnlineEventAttendanceMode",
                    EventAttendanceMode.Mixed => "MixedEventAttendanceMode",
                    _ => "OfflineEventAttendanceMode",
                });
                Put(d, "eventStatus", n.Status is { } s ? Schema + "Event" + s : null);
                var locations = new List<object?>();
                if (n.Location is not null) locations.Add(Write(n.Location, ctx));
                if (Url(ctx, n.OnlineUrl, "onlineUrl") is { } online)
                    locations.Add(new Dictionary<string, object?> { ["@type"] = "VirtualLocation", ["url"] = online });
                if (locations.Count == 1) d["location"] = locations[0];
                else if (locations.Count > 1) d["location"] = locations;
                Put(d, "description", n.Description);
                Put(d, "image", Urls(ctx, n.Images, "image"));
                Put(d, "organizer", Child(n.Organizer, ctx));
                Put(d, "performer", Children(n.Performers, ctx));
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "offers", Children(n.Offers, ctx));
                break;
            case BrandNode n:
                Start(d, ctx, "Brand", n);
                Put(d, "name", n.Name);
                break;
            case OfferNode n:
                Start(d, ctx, "Offer", n);
                Put(d, "price", n.Price);
                Put(d, "priceCurrency", Currency(ctx, n.PriceCurrency));
                Put(d, "availability", n.Availability is { } av ? Schema + av : null);
                Put(d, "itemCondition", n.ItemCondition is { } ic ? Schema + ic + "Condition" : null);
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "priceValidUntil", DateFormatter.Format(n.PriceValidUntil, n.TimeZone, ctx, "priceValidUntil"));
                Put(d, "validFrom", DateFormatter.Format(n.ValidFrom, n.TimeZone, ctx, "validFrom"));
                Put(d, "validThrough", DateFormatter.Format(n.ValidThrough, n.TimeZone, ctx, "validThrough"));
                Put(d, "seller", Child(n.Seller, ctx));
                break;
            case AggregateOfferNode n:
                Start(d, ctx, "AggregateOffer", n);
                Put(d, "lowPrice", n.LowPrice);
                Put(d, "highPrice", n.HighPrice);
                Put(d, "priceCurrency", Currency(ctx, n.PriceCurrency));
                Put(d, "offerCount", n.OfferCount);
                break;
            case RatingNode n:
                Start(d, ctx, "Rating", n);
                Put(d, "ratingValue", n.RatingValue);
                Put(d, "bestRating", n.BestRating);
                Put(d, "worstRating", n.WorstRating);
                break;
            case AggregateRatingNode n:
                Start(d, ctx, "AggregateRating", n);
                Put(d, "ratingValue", n.RatingValue);
                Put(d, "ratingCount", n.RatingCount);
                Put(d, "reviewCount", n.ReviewCount);
                Put(d, "bestRating", n.BestRating);
                Put(d, "worstRating", n.WorstRating);
                Put(d, "itemReviewed", Child(n.ItemReviewed, ctx));
                break;
            case ReviewNode n:
                Start(d, ctx, "Review", n);
                Put(d, "author", Child(n.Author, ctx));
                Put(d, "reviewRating", Child(n.ReviewRating, ctx));
                Put(d, "itemReviewed", Child(n.ItemReviewed, ctx));
                Put(d, "name", n.Name);
                Put(d, "reviewBody", n.ReviewBody);
                Put(d, "datePublished", DateFormatter.Format(n.DatePublished, n.TimeZone, ctx, "datePublished"));
                break;
            case ProductNode n:
                Start(d, ctx, "Product", n);
                Put(d, "name", n.Name);
                Put(d, "image", Urls(ctx, n.Images, "image"));
                Put(d, "description", n.Description);
                Put(d, "sku", n.Sku);
                Put(d, "mpn", n.Mpn);
                if (Gtin(ctx, n.Gtin) is { } g) d["gtin" + g.Length] = g;
                Put(d, "brand", Child(n.Brand, ctx));
                Put(d, "category", n.Category);
                Put(d, "color", n.Color);
                Put(d, "size", n.Size);
                Put(d, "material", n.Material);
                Put(d, "pattern", n.Pattern);
                var offers = new List<object?>();
                if (n.Offers is not null) offers.AddRange(n.Offers.Select(o => (object?)Write(o, ctx)));
                if (n.AggregateOffer is not null) offers.Add(Write(n.AggregateOffer, ctx));
                if (offers.Count == 1) d["offers"] = offers[0];
                else if (offers.Count > 1) d["offers"] = offers;
                Put(d, "review", Children(n.Reviews, ctx));
                Put(d, "aggregateRating", Child(n.AggregateRating, ctx));
                Put(d, "url", Url(ctx, n.Url, "url"));
                break;
            case RawStructuredDataNode n:
                if (string.IsNullOrWhiteSpace(n.Type))
                {
                    ctx.Error(Diagnostics.MalformedNode, "RawStructuredDataNode.Type is required; the node is omitted.");
                    return d;
                }

                Start(d, ctx, n.Type.Trim(), n);
                if (n.Properties is not null)
                    foreach (var (key, value) in n.Properties)
                    {
                        if (key == "@context") continue;
                        if (key is "@id" or "@type")
                        {
                            ctx.Error(Diagnostics.MalformedNode, $"Properties key '{key}' is ignored; set the node's Id or Type instead.");
                            continue;
                        }

                        Put(d, key, NormalizeRaw(value, ctx));
                    }

                break;
            case ProductGroupNode n:
                Start(d, ctx, "ProductGroup", n);
                Put(d, "name", n.Name);
                Put(d, "description", n.Description);
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "brand", Child(n.Brand, ctx));
                Put(d, "productGroupID", n.ProductGroupId);
                if (n.VariesBy is { Count: > 0 } vb)
                {
                    var vals = vb.Where(static v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim())
                        .Select(static v => v.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || v.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? v : Schema + v)
                        .ToList();
                    if (vals.Count > 0) d["variesBy"] = vals.Count == 1 ? vals[0] : vals;
                }

                Put(d, "hasVariant", Children(n.HasVariant, ctx));
                break;
            case CollectionPageNode n:
                Start(d, ctx, "CollectionPage", n);
                Put(d, "name", n.Name);
                Put(d, "description", n.Description);
                Put(d, "url", Url(ctx, n.Url, "url"));
                Put(d, "mainEntity", Child(n.MainEntity, ctx));
                break;
            case ItemListNode n:
                Start(d, ctx, "ItemList", n);
                Put(d, "name", n.Name);
                if (n.Items is { Count: > 0 })
                {
                    d["numberOfItems"] = n.Items.Count;
                    var list = new List<object?>();
                    for (var i = 0; i < n.Items.Count; i++) list.Add(WriteListItem(n.Items[i], ctx, i + 1));
                    d["itemListElement"] = list;
                }

                break;
            case ListItemNode n:
                return WriteListItem(n, ctx, null);
            default:
                throw new NotSupportedException($"Unsupported node type {node.GetType().Name}.");
        }

        MergeExtra(d, node, ctx);
        return d;
    }

    private static Dictionary<string, object?> WriteListItem(ListItemNode n, NodeWriteContext ctx, int? position)
    {
        var d = new Dictionary<string, object?>();
        Start(d, ctx, "ListItem", n);
        if (position is { } p) d["position"] = p;
        Put(d, "name", n.Name);
        Put(d, "url", Url(ctx, n.Url, "url"));
        Put(d, "item", Child(n.Item, ctx));
        MergeExtra(d, n, ctx);
        return d;
    }

    private static object? NormalizeRaw(object? value, NodeWriteContext ctx) => value switch
    {
        StructuredDataNode n => Write(n, ctx),
        string or null => value,
        IReadOnlyDictionary<string, object?> m => m.ToDictionary(static kv => kv.Key, kv => NormalizeRaw(kv.Value, ctx)),
        System.Collections.IEnumerable e => e.Cast<object?>().Select(v => NormalizeRaw(v, ctx)).ToList(),
        _ => value,
    };

    private static string? Currency(NodeWriteContext ctx, string? code)
    {
        if (code is null or "") return null;
        if (code.Length == 3 && code.All(static c => c is >= 'A' and <= 'Z')) return code;
        ctx.Error(Diagnostics.MalformedNode, "priceCurrency must be a 3-letter uppercase ISO 4217 code; the property is omitted.");
        return null;
    }

    private static string? Gtin(NodeWriteContext ctx, string? gtin)
    {
        if (gtin is null or "") return null;
        if (gtin.Length is 8 or 12 or 13 or 14 && gtin.All(static c => c is >= '0' and <= '9')) return gtin;
        ctx.Error(Diagnostics.MalformedNode, "gtin must be digits only with a length of 8, 12, 13 or 14; the property is omitted.");
        return null;
    }

    private static void Start(Dictionary<string, object?> d, NodeWriteContext ctx, string type, StructuredDataNode node)
    {
        d["@type"] = type;
        if (node.Id is not null) Id(d, ctx, node.Id);
    }

    private static void Id(Dictionary<string, object?> d, NodeWriteContext ctx, string? id) => Put(d, "@id", Url(ctx, id, "@id"));

    private static string? Url(NodeWriteContext ctx, string? url, string property) => UrlResolver.Resolve(ctx, url, property);

    private static object? Urls(NodeWriteContext ctx, IReadOnlyList<string>? urls, string property)
    {
        if (urls is null or { Count: 0 }) return null;
        var list = urls.Select(u => Url(ctx, u, property)).Where(static u => u is not null).ToList();
        return list.Count == 0 ? null : list.Count == 1 ? list[0] : list;
    }

    private static object? Child(StructuredDataNode? node, NodeWriteContext ctx) => node is null ? null : Write(node, ctx);

    private static object? Children<T>(IReadOnlyList<T>? nodes, NodeWriteContext ctx) where T : StructuredDataNode
    {
        if (nodes is null or { Count: 0 }) return null;
        var list = nodes.Select(n => (object?)Write(n, ctx)).ToList();
        return list.Count == 1 ? list[0] : list;
    }

    private static void MergeExtra(Dictionary<string, object?> d, StructuredDataNode node, NodeWriteContext ctx)
    {
        if (node.Extra is null) return;
        foreach (var (key, value) in node.Extra)
        {
            if (key is "@id" or "@type")
            {
                ctx.Warn(Diagnostics.MalformedNode, $"Extra key '{DiagnosticText.Safe(key)}' is ignored; set the node's Id instead.");
                continue;
            }

            d[key] = Normalize(value, ctx);
        }
    }

    private static object? Normalize(object? value, NodeWriteContext ctx) => value switch
    {
        StructuredDataNode n => Write(n, ctx),
        _ => value,
    };

    private static void Put(Dictionary<string, object?> d, string key, object? value)
    {
        if (value is null or "") return;
        d[key] = value;
    }
}
