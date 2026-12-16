using System.Text.Json;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     Advisory Google-guidance rules over serialized JSON-LD (BEVEL120 error, BEVEL121 warning, BEVEL124 warning). Messages
///     carry only property names, the sanitized node @id and the doc URL, never content values. Nothing is auto-filled.
/// </summary>
internal sealed class JsonLdDocumentRules : IJsonLdDocumentRules
{
    public IEnumerable<StructuredDataIssue> Check(JsonElement root)
    {
        var nodes = new List<(JsonElement Node, bool IsVariant)>();
        Collect(root, nodes, 0);
        var byId = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (n, _) in nodes)
            if (Id(n) is { } id && !IsRef(n)) byId.TryAdd(id, n);

        var issues = new List<StructuredDataIssue>();
        var events = 0;
        foreach (var (node, isVariant) in nodes)
        {
            if (IsRef(node)) continue;
            var types = TypesOf(node);
            if (types.Count == 0) continue;
            var label = Label(node);
            var safeId = Id(node) is { } nid ? DiagnosticText.Safe(nid) : null;
            foreach (var g in GoogleGuidance.Types)
            {
                if (!g.Names.Any(types.Contains)) continue;
                var start = issues.Count;
                foreach (var p in g.Required)
                    if (!Has(node, p, byId) && !Special(g, p)) Err(issues, g, label, $"missing required property '{p}'", p);
                foreach (var p in g.Recommended)
                    if (!Has(node, p, byId)) Warn(issues, g, label, $"missing recommended property '{p}'", p);
                if (g == GoogleGuidance.Event) { events++; CheckEvent(node, byId, issues, label); }
                else if (g == GoogleGuidance.BreadcrumbList) CheckBreadcrumb(node, byId, issues, label);
                else if (g == GoogleGuidance.ProfilePage) CheckProfile(node, byId, issues, label);
                if (g == GoogleGuidance.Product) CheckProduct(node, byId, issues, label, isVariant);
                else if (g == GoogleGuidance.AggregateOffer) { } // table-driven only
                else if (g == GoogleGuidance.Review) CheckReview(node, byId, issues, label, GoogleGuidance.Review, standalone: true, parentHasName: true);
                else if (g == GoogleGuidance.AggregateRating) CheckAggregateRating(node, byId, issues, label, standalone: true);
                if (g == GoogleGuidance.Event) CheckEventOffers(node, byId, issues, label);
                for (var k = start; k < issues.Count; k++)
                    issues[k] = issues[k] with { NodeId = safeId, NodeType = issues[k].NodeType ?? g.Key, DocUrl = issues[k].DocUrl ?? g.DocUrl };
            }
        }

        if (events > 1)
            issues.Add(new("BEVEL124", IssueSeverity.Warning,
                $"Document contains {events} Event nodes; Google expects a page to be about one event. See {GoogleGuidance.Event.DocUrl}")
            { NodeType = "Event", DocUrl = GoogleGuidance.Event.DocUrl });
        return issues;
    }

    /// <summary>
    ///     Render-time merchant listing checks for one Product written from a node marked
    ///     <see cref="ProductResultTarget.MerchantListing"/>. <paramref name="graph"/> resolves <c>@id</c> references.
    /// </summary>
    internal static IEnumerable<StructuredDataIssue> CheckMerchantListing(JsonElement product, JsonElement graph, DateOnly today)
    {
        var nodes = new List<(JsonElement Node, bool IsVariant)>();
        Collect(graph, nodes, 0);
        var byId = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (n, _) in nodes)
            if (Id(n) is { } id && !IsRef(n)) byId.TryAdd(id, n);

        var issues = new List<StructuredDataIssue>();
        var g = GoogleGuidance.MerchantListing;
        var label = Label(product);
        foreach (var p in new[] { "name", "image" })
            if (!Has(product, p, byId)) Err(issues, g, label, $"missing required property '{p}'", p);

        var offers = Values(product, "offers").Select(v => Resolve(v, byId)).Where(v => v.ValueKind == JsonValueKind.Object).ToList();
        var plain = offers.Where(o => !TypesOf(o).Contains("AggregateOffer")).ToList();
        if (plain.Count == 0)
            Err(issues, g, label, offers.Count == 0 ? "missing required property 'offers' with at least one Offer"
                : "'offers' must contain at least one Offer; AggregateOffer is not allowed", "offers");
        else if (offers.Count != plain.Count)
            Warn(issues, g, label, "AggregateOffer is not used for merchant listings", "offers");

        var gm = GoogleGuidance.MerchantOffer;
        var i = 0;
        foreach (var o in plain)
        {
            var at = $"offers[{i++}]";
            if (!HasPrice(o, byId, "price")) Err(issues, gm, label, $"{at} is missing required property 'price'", "offers.price");
            else if (PriceOf(o, byId) is { } pr && pr <= 0)
                Err(issues, gm, label, $"{at} 'price' must be greater than 0", "offers.price");
            if (!Has(o, "priceCurrency", byId)) Err(issues, gm, label, $"{at} is missing required property 'priceCurrency'", "offers.priceCurrency");
            foreach (var p in gm.Recommended)
                if (!Has(o, p, byId)) Warn(issues, gm, label, $"{at} is missing recommended property '{p}'", "offers." + p);
            if (Values(o, "priceValidUntil").FirstOrDefault() is { ValueKind: JsonValueKind.String } pv
                && DateOnly.TryParse(pv.GetString()!.AsSpan(0, Math.Min(10, pv.GetString()!.Length)), System.Globalization.CultureInfo.InvariantCulture, out var until)
                && until < today)
                Warn(issues, gm, label, $"{at} 'priceValidUntil' has expired", "offers.priceValidUntil");
        }

        if (!Has(product, "description", byId)) Warn(issues, g, label, "missing recommended property 'description'", "description");
        var brand = Values(product, "brand").Select(v => Resolve(v, byId)).FirstOrDefault(v => v.ValueKind != JsonValueKind.Undefined);
        var brandNamed = brand.ValueKind == JsonValueKind.String ? !string.IsNullOrWhiteSpace(brand.GetString())
            : brand.ValueKind == JsonValueKind.Object && Has(brand, "name", byId);
        if (!brandNamed) Warn(issues, g, label, "missing recommended property 'brand.name'", "brand.name");
        if (!new[] { "sku", "mpn", "gtin", "gtin8", "gtin12", "gtin13", "gtin14" }.Any(p => Has(product, p, byId)))
            Warn(issues, g, label, "missing recommended property 'gtin', 'mpn' or 'sku' (at least one)", "gtin/mpn/sku");
        // Google's merchant-listing guide: a sku must not contain whitespace. The value itself is never logged (L1).
        if (product.TryGetProperty("sku", out var sku) && sku.ValueKind == JsonValueKind.String
            && sku.GetString()!.Any(char.IsWhiteSpace))
            Warn(issues, g, label, "'sku' should not contain whitespace", "sku");
        foreach (var p in new[] { "shippingDetails", "hasMerchantReturnPolicy" })
            if (!Has(product, p, byId) && !plain.Any(o => Has(o, p, byId)))
                Warn(issues, g, label, $"missing recommended property '{p}' (set it through Extra)", p);

        var safeId = Id(product) is { } nid ? DiagnosticText.Safe(nid) : null;
        return issues.Select(x => x with { NodeId = safeId });
    }

    private static decimal? PriceOf(JsonElement o, Dictionary<string, JsonElement> byId)
    {
        foreach (var v in Values(o, "price").Concat(Values(o, "priceSpecification").Select(v => Resolve(v, byId)).SelectMany(ps => Values(ps, "price"))))
        {
            if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d)) return d;
            if (v.ValueKind == JsonValueKind.String && decimal.TryParse(v.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return d;
        }

        return null;
    }

    // Required entries that are checked structurally instead of by presence only.
    private static bool Special(GoogleGuidance.TypeGuidance g, string p) =>
        (g == GoogleGuidance.BreadcrumbList && p == "itemListElement") || (g == GoogleGuidance.Event && p == "location")
        || (g == GoogleGuidance.ProfilePage && p == "mainEntity");

    private static void CheckProduct(JsonElement node, Dictionary<string, JsonElement> byId, List<StructuredDataIssue> issues, string label, bool isVariant)
    {
        var g = GoogleGuidance.Product;
        if (!isVariant && !Has(node, "review", byId) && !Has(node, "aggregateRating", byId) && !Has(node, "offers", byId))
            Err(issues, g, label, "needs at least one of 'review', 'aggregateRating' or 'offers'", "offers");
        var i = 0;
        foreach (var o0 in Values(node, "offers"))
        {
            var o = Resolve(o0, byId);
            var at = $"offers[{i++}]";
            if (o.ValueKind != JsonValueKind.Object) continue;
            var t = TypesOf(o);
            if (t.Contains("AggregateOffer"))
            {
                CheckGuidance(o, byId, issues, label, GoogleGuidance.AggregateOffer, at);
                continue;
            }

            var gp = GoogleGuidance.ProductOffer;
            if (!HasPrice(o, byId, "price")) Err(issues, gp, label, $"{at} is missing required property 'price'", "offers.price");
            foreach (var p in gp.Recommended)
                if (!Has(o, p, byId)) Warn(issues, gp, label, $"{at} is missing recommended property '{p}'", "offers." + p);
        }

        foreach (var r0 in Values(node, "review"))
            if (Resolve(r0, byId) is { ValueKind: JsonValueKind.Object } r)
                CheckReview(r, byId, issues, label, GoogleGuidance.Review, standalone: false, parentHasName: Has(node, "name", byId));
        if (Values(node, "aggregateRating").Select(v => Resolve(v, byId)).FirstOrDefault(v => v.ValueKind == JsonValueKind.Object) is { ValueKind: JsonValueKind.Object } ar)
            CheckAggregateRating(ar, byId, issues, label, standalone: false);
    }

    private static void CheckGuidance(JsonElement o, Dictionary<string, JsonElement> byId, List<StructuredDataIssue> issues, string label,
        GoogleGuidance.TypeGuidance g, string at)
    {
        foreach (var p in g.Required)
            if (!Has(o, p, byId)) Err(issues, g, label, $"{at} is missing required property '{p}'", "offers." + p);
        foreach (var p in g.Recommended)
            if (!Has(o, p, byId)) Warn(issues, g, label, $"{at} is missing recommended property '{p}'", "offers." + p);
    }

    private static bool HasPrice(JsonElement o, Dictionary<string, JsonElement> byId, string prop) =>
        Has(o, prop, byId) || Values(o, "priceSpecification").Select(v => Resolve(v, byId)).Any(ps => Has(ps, prop, byId));

    private static void CheckReview(JsonElement r, Dictionary<string, JsonElement> byId, List<StructuredDataIssue> issues, string label,
        GoogleGuidance.TypeGuidance g, bool standalone, bool parentHasName)
    {
        var at = standalone ? "" : "nested review: ";
        // Standalone nodes are also checked by the table loop for 'author' and 'datePublished'; only the rest is structural here.
        if (!standalone && !Has(r, "author", byId)) Err(issues, g, label, at + "missing required property 'author'", "review.author");
        if (!standalone && !Has(r, "datePublished", byId)) Warn(issues, g, label, at + "missing recommended property 'datePublished'", "review.datePublished");
        var rating = Values(r, "reviewRating").Select(v => Resolve(v, byId)).FirstOrDefault(v => v.ValueKind == JsonValueKind.Object);
        if (rating.ValueKind != JsonValueKind.Object || !Has(rating, "ratingValue", byId))
            Err(issues, g, label, at + "missing required property 'reviewRating.ratingValue'", "reviewRating.ratingValue");
        else
        {
            if (!Has(rating, "bestRating", byId)) Warn(issues, g, label, at + "missing recommended property 'reviewRating.bestRating'", "reviewRating.bestRating");
            if (!Has(rating, "worstRating", byId)) Warn(issues, g, label, at + "missing recommended property 'reviewRating.worstRating'", "reviewRating.worstRating");
        }

        var author = Values(r, "author").Select(v => Resolve(v, byId)).FirstOrDefault(v => v.ValueKind != JsonValueKind.Undefined);
        var authorName = author.ValueKind == JsonValueKind.String ? author.GetString()
            : author.ValueKind == JsonValueKind.Object && author.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String ? nm.GetString() : null;
        if (authorName is { Length: >= 100 })
            Warn(issues, g, label, at + "author name should be under 100 characters", "review.author.name");
        if (standalone)
        {
            var item = Values(r, "itemReviewed").Select(v => Resolve(v, byId)).FirstOrDefault(v => v.ValueKind == JsonValueKind.Object);
            if (item.ValueKind != JsonValueKind.Object || !Has(item, "name", byId))
                Err(issues, g, label, "missing required property 'itemReviewed' with a 'name'", "itemReviewed.name");
        }
        else if (!parentHasName)
            Err(issues, g, label, at + "the reviewed item (parent) must have a 'name'", "name");
    }

    private static void CheckAggregateRating(JsonElement ar, Dictionary<string, JsonElement> byId, List<StructuredDataIssue> issues, string label, bool standalone)
    {
        var g = GoogleGuidance.AggregateRating;
        var at = standalone ? "" : "nested aggregateRating: ";
        if (!standalone)
        {
            if (!Has(ar, "ratingValue", byId)) Err(issues, g, label, at + "missing required property 'ratingValue'", "aggregateRating.ratingValue");
            foreach (var p in g.Recommended)
                if (!Has(ar, p, byId)) Warn(issues, g, label, at + $"missing recommended property '{p}'", "aggregateRating." + p);
        }

        if (!Has(ar, "ratingCount", byId) && !Has(ar, "reviewCount", byId))
            Err(issues, g, label, at + "needs one of 'ratingCount' or 'reviewCount'", "ratingCount");
        if (standalone)
        {
            var item = Values(ar, "itemReviewed").Select(v => Resolve(v, byId)).FirstOrDefault(v => v.ValueKind == JsonValueKind.Object);
            if (item.ValueKind != JsonValueKind.Object || !Has(item, "name", byId))
                Err(issues, g, label, "missing required property 'itemReviewed' with a 'name'", "itemReviewed.name");
        }
    }

    private static readonly string[] EventAvailability = ["InStock", "SoldOut", "PreOrder"];

    private static void CheckEventOffers(JsonElement node, Dictionary<string, JsonElement> byId, List<StructuredDataIssue> issues, string label)
    {
        var g = GoogleGuidance.EventOffer;
        var i = 0;
        foreach (var o0 in Values(node, "offers"))
        {
            var o = Resolve(o0, byId);
            var at = $"offers[{i++}]";
            if (o.ValueKind != JsonValueKind.Object) continue;
            foreach (var p in g.Recommended)
            {
                if (Has(o, p, byId) || (p == "price" && HasPrice(o, byId, "price"))) continue;
                if (p == "availability" && Has(o, "validFrom", byId)) continue; // not on sale yet: availability is left out
                Warn(issues, g, label, $"{at} is missing recommended property '{p}'", "offers." + p);
            }

            if (Values(o, "availability").FirstOrDefault() is { ValueKind: JsonValueKind.String } a && a.GetString() is { } av
                && !EventAvailability.Any(x => av == "https://schema.org/" + x || av == "http://schema.org/" + x || av == x))
                Warn(issues, g, label, $"{at} 'availability' should be InStock, SoldOut or PreOrder for events", "offers.availability");
        }
    }

    private static void CheckBreadcrumb(JsonElement node, Dictionary<string, JsonElement> byId, List<StructuredDataIssue> issues, string label)
    {
        var g = GoogleGuidance.BreadcrumbList;
        var items = Values(node, "itemListElement").Select(v => Resolve(v, byId)).ToList();
        if (items.Count < 2) { Err(issues, g, label, "itemListElement must contain at least 2 ListItem entries", "itemListElement"); }
        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            if (it.ValueKind != JsonValueKind.Object) { Err(issues, g, label, $"itemListElement[{i}] is not an object", "itemListElement"); continue; }
            if (!Has(it, "position", byId)) Err(issues, g, label, $"itemListElement[{i}] missing required property 'position'", "position");
            if (!Has(it, "name", byId) && !(it.TryGetProperty("item", out var inner) && Resolve(inner, byId) is { ValueKind: JsonValueKind.Object } io && Has(io, "name", byId)))
                Err(issues, g, label, $"itemListElement[{i}] missing required property 'name'", "name");
            if (i < items.Count - 1 && !Has(it, "item", byId)) Err(issues, g, label, $"itemListElement[{i}] missing required property 'item' (only the last item may omit it)", "item");
        }
    }

    private static void CheckEvent(JsonElement node, Dictionary<string, JsonElement> byId, List<StructuredDataIssue> issues, string label)
    {
        var g = GoogleGuidance.Event;
        if (!Has(node, "location", byId)) { Err(issues, g, label, "missing required property 'location'", "location"); return; }
        foreach (var loc0 in Values(node, "location"))
        {
            var loc = Resolve(loc0, byId);
            if (loc.ValueKind != JsonValueKind.Object) continue; // plain-string location is not a Place; reported below
            var types = TypesOf(loc);
            if (types.Contains("VirtualLocation")) continue; // virtual-only events are excluded by Google; not validated
            if (!Has(loc, "name", byId)) Err(issues, g, label, "location is missing required property 'name'", "location.name");
            if (!Has(loc, "address", byId)) Err(issues, g, label, "location is missing required property 'address'", "location.address");
        }

        if (Values(node, "location").All(v => Resolve(v, byId).ValueKind != JsonValueKind.Object))
            Err(issues, g, label, "location must be a Place object with 'name' and 'address'", "location");
    }

    private static void CheckProfile(JsonElement node, Dictionary<string, JsonElement> byId, List<StructuredDataIssue> issues, string label)
    {
        var g = GoogleGuidance.ProfilePage;
        var me = Values(node, "mainEntity").Select(v => Resolve(v, byId)).FirstOrDefault(v => v.ValueKind == JsonValueKind.Object);
        if (me.ValueKind != JsonValueKind.Object) { Err(issues, g, label, "missing required property 'mainEntity'", "mainEntity"); return; }
        if (!Has(me, "name", byId) && !Has(me, "alternateName", byId))
            Err(issues, g, label, "mainEntity is missing required property 'name' (or 'alternateName')", "mainEntity.name");
    }

    private static void Err(List<StructuredDataIssue> l, GoogleGuidance.TypeGuidance g, string label, string what, string? prop = null) =>
        l.Add(new("BEVEL120", IssueSeverity.Error, Msg(g, label, what)) { Property = prop, NodeType = g.Key, DocUrl = g.DocUrl });

    private static void Warn(List<StructuredDataIssue> l, GoogleGuidance.TypeGuidance g, string label, string what, string? prop = null) =>
        l.Add(new("BEVEL121", IssueSeverity.Warning, Msg(g, label, what)) { Property = prop, NodeType = g.Key, DocUrl = g.DocUrl });

    private static string Msg(GoogleGuidance.TypeGuidance g, string label, string what) =>
        $"{g.Key} node {label}: {what}. See {g.DocUrl}" + (g.GoogleType ? "" : " (TechArticle is not a Google Article type; Article guidance used as a guide)");

    private static string Label(JsonElement n) => Id(n) is { } id ? $"'{DiagnosticText.Safe(id)}'" : "(no @id)";

    private static string? Id(JsonElement n) =>
        n.ValueKind == JsonValueKind.Object && n.TryGetProperty("@id", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool IsRef(JsonElement n) =>
        n.ValueKind == JsonValueKind.Object && n.TryGetProperty("@id", out _) && n.EnumerateObject().Count() == 1;

    private static JsonElement Resolve(JsonElement v, Dictionary<string, JsonElement> byId) =>
        IsRef(v) && Id(v) is { } id && byId.TryGetValue(id, out var t) ? t : v;

    private static IEnumerable<JsonElement> Values(JsonElement n, string prop)
    {
        if (n.ValueKind != JsonValueKind.Object || !n.TryGetProperty(prop, out var v)) yield break;
        if (v.ValueKind == JsonValueKind.Array) { foreach (var e in v.EnumerateArray()) yield return e; }
        else yield return v;
    }

    private static bool Has(JsonElement n, string prop, Dictionary<string, JsonElement> byId)
    {
        foreach (var v in Values(n, prop))
        {
            switch (v.ValueKind)
            {
                case JsonValueKind.Null or JsonValueKind.Undefined: continue;
                case JsonValueKind.String when string.IsNullOrWhiteSpace(v.GetString()): continue;
                case JsonValueKind.Object when !v.EnumerateObject().Any(): continue;
                default: return true;
            }
        }

        return false;
    }

    private static HashSet<string> TypesOf(JsonElement n)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (n.ValueKind != JsonValueKind.Object || !n.TryGetProperty("@type", out var t)) return set;
        if (t.ValueKind == JsonValueKind.String) set.Add(t.GetString()!);
        else if (t.ValueKind == JsonValueKind.Array)
            foreach (var e in t.EnumerateArray()) if (e.ValueKind == JsonValueKind.String) set.Add(e.GetString()!);
        return set;
    }

    private static void Collect(JsonElement e, List<(JsonElement Node, bool IsVariant)> into, int depth, bool isVariant = false)
    {
        if (depth > 8) return;
        if (e.ValueKind == JsonValueKind.Array) { foreach (var i in e.EnumerateArray()) Collect(i, into, depth + 1, isVariant); return; }
        if (e.ValueKind != JsonValueKind.Object) return;
        if (e.TryGetProperty("@graph", out var g)) { Collect(g, into, depth + 1, isVariant); if (!e.TryGetProperty("@type", out _)) return; }
        into.Add((e, isVariant));
        // ProductGroup variants are Product nodes nested under hasVariant; validate them while exempting standalone review/rating/offers.
        if (TypesOf(e).Contains("ProductGroup")) foreach (var v in Values(e, "hasVariant")) Collect(v, into, depth + 1, isVariant: true);
    }
}
