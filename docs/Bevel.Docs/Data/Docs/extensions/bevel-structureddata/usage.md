---
title: Use it
description: Emit JSON-LD with JsonLd, build a linked graph with typed nodes, handle dates and time zones, and describe articles, people, events and breadcrumbs.
order: 3
since: "0.7"
---

This page shows how to describe the things most sites have: articles, authors, events and breadcrumbs. Start with the
Razor example, then read the sections for the nodes you need.

```razor title="Pages/PostPage.razor" nocompile
<StructuredDataNode Item="Post" Node="@(new ArticleNode
  {
    Id = StructuredDataIds.Article(Links, postUrl),
    Type = ArticleType.BlogPosting,
    Headline = Post.Title,
    Url = postUrl,
    DatePublished = Post.Date,
  })" />
```

You have two tools. `<JsonLd />` writes any value you give it as one safe script. `<StructuredDataNode />` adds a typed
node to the page's graph, and the single `<StructuredData />` in your layout writes the merged result. Use nodes for the
common types. Use `<JsonLd />` for anything the nodes do not cover.

## JsonLd: write any value

`<JsonLd />` serializes an object, a dictionary, a record, a `JsonNode` or a `JsonElement`, and writes it in a
`<script type="application/ld+json">` element. It needs no `SiteUrl` and does not validate your content.

```razor title="Pages/AboutPage.razor" nocompile
<JsonLd Value="@(new
  {
    @context = "https://schema.org",
    @type = "WebPage",
    name = "About",
  })" />
```

```csharp title="A dictionary works too"
var value = new Dictionary<string, object?>
{
    ["@context"] = "https://schema.org",
    ["@type"] = "WebPage",
    ["name"] = "About",
};

string json = JsonLdSerializer.Serialize(value);
```

- A `string` is written as a JSON string literal. There is no way to pass raw JSON text and have it trusted.
- `null` renders nothing.
- `<`, `>`, `&`, U+2028 and U+2029 are escaped, so a `</script` in a title cannot end the element. This follows how the
  HTML parser reads [script data](https://html.spec.whatwg.org/multipage/parsing.html#script-data-state) and the default
  `System.Text.Json` [character escaping](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/character-encoding).
- Pass `Nonce` if your CSP needs one.

> [!NOTE]
> **Schema.NET.** [Schema.NET](https://github.com/RehanSaeed/Schema.NET)
> ([NuGet](https://www.nuget.org/packages/Schema.NET)) is a .NET library with typed schema.org classes.
> `Bevel.StructuredData` does not depend on it. `<JsonLd Value="...">` takes any JSON-serializable object, so you can pass
> a Schema.NET object. Check its output in the Rich Results Test, and keep Bevel's serializer in charge of the final
> escaping instead of calling the library's own HTML helper.

## The graph model

Nodes on a page become one script:

<Screenshot Src="/img/bevel-structureddata/jsonld-graph-light.png" Dark="/img/bevel-structureddata/jsonld-graph-dark.png" Alt="Diagram of one validated JSON-LD script holding a linked schema.org graph. Organization, WebSite, and Person site-level nodes connect via stable @id references (publisher, isPartOf, author) to page-level BlogPosting or ProductNode and BreadcrumbList nodes, merged by a single StructuredData component." Caption="Site-level and page-level nodes linked by @id inside one @graph script." />

```json title="Output shape" nocompile
{
    "@context": "https://schema.org",
    "@graph": [
        {
            "@type": "WebSite",
            "@id": "https://example.com/#website"
        },
        {
            "@type": "BlogPosting",
            "@id": "https://example.com/posts/hello/#article",
            "isPartOf": {
                "@id": "https://example.com/#website"
            }
        }
    ]
}
```

In JSON-LD, `@id` names a node and `@graph` holds several nodes ([JSON-LD 1.1](https://www.w3.org/TR/json-ld11/)).
Giving nodes absolute ids lets one node point at another with `{ "@id": "..." }` instead of repeating it.

### Id conventions

`StructuredDataIds` builds ids from `SiteUrl` and `PathBase`, so they stay stable between pages and builds.

| Helper                             | Result                                                                 |
|------------------------------------|------------------------------------------------------------------------|
| `WebSite(links)`                   | `{site}/#website`                                                      |
| `Organization(links)`              | `{site}/#organization`                                                 |
| `Article(links, pageUrl)`          | `{pageUrl}#article`                                                    |
| `Breadcrumb(links, pageUrl)`       | `{pageUrl}#breadcrumb`                                                 |
| `Event(links, pageUrl)`            | `{pageUrl}#event`                                                      |
| `Product(links, pageUrl)`          | `{pageUrl}#product`                                                    |
| `Person(links, slug)`              | `{site}/#person-{slug}` (slug lower-cased, reduced to `a-z 0-9 - _ .`) |
| `PersonFromUrl(links, profileUrl)` | `{profileUrl}#person`                                                  |

`links` is an `ISiteLinks`. A site-relative page URL is made absolute for you.

### Automatic links

- An `ArticleNode` with no `Publisher` points at your Organization, and with no `IsPartOf` points at your WebSite, when
  your options define them.
- Two nodes with the same `@id` and the same content collapse into one. A bare reference gives way to the full node. Two
  nodes with the same `@id` and different content fail with [[BEVEL122]].
- To refer to a node you wrote elsewhere, use `new NodeRef(id)`.

## Dates and time zones

Date properties take a `SchemaDate`, which converts from three types:

| You pass                     | It writes                                                                   |
|------------------------------|-----------------------------------------------------------------------------|
| `DateOnly`                   | `2026-12-03`                                                                |
| `DateTimeOffset`             | `2026-12-03T09:00:00-05:00`                                                 |
| `DateTime` with `Kind = Utc` | `2026-12-03T14:00:00Z`                                                      |
| `DateTime` of another kind   | A wall-clock time. Set the node's `TimeZone` so the offset can be computed. |

An event time without an offset is ambiguous. If your data has only a local time, set `TimeZone` on the node to the
venue's zone, as the conference sample does:

<<< @/samples/Bevel.Conference/Pages/SessionPage.razor#structured-data-session

<<< @/samples/Bevel.Conference/Pages/SessionPage.razor#structured-data-event

Without a `TimeZone`, a non-UTC `DateTime` is written with no offset and Bevel logs a warning. Sub-second precision is
dropped.

## Types

Each section links the schema.org type and Google's guide. Google only defines rich results for some types, so a type
being valid schema.org does not mean search will show it.

### WebSite and Organization

You set both in your options, and the package writes them on every page (turn that off with
`IncludeSiteNodesOnEveryPage = false`). See [Set it up](xref:extensions/bevel-structureddata/setup#options).

```csharp title="Program.cs"
builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "The Bevel Dispatch";
    o.SiteAlternateName = "Dispatch";
    o.OrganizationName = "Bevel Dispatch Ltd";
    o.OrganizationLogo = "/img/logo.png";
    o.OrganizationSameAs = ["https://mastodon.social/@dispatch"];
});
```

Google reads the site name from a `WebSite` node on your home page
([site names](https://developers.google.com/search/docs/appearance/site-names)) and uses an `Organization` for logo and
identity details
([Organization guide](https://developers.google.com/search/docs/appearance/structured-data/organization)).
Types: [WebSite](https://schema.org/WebSite), [Organization](https://schema.org/Organization).

### Person

`PersonNode` describes an author or performer. Give it an id so every post by the same person points at one node.

```csharp title="Author node"
var author = new PersonNode
{
    Id = StructuredDataIds.Person(links, "ada"),
    Name = "Ada Lovelace",
    Url = "/authors/ada/",
    JobTitle = "Editor",
};
```

Google recommends a `name` plus a `url` or `sameAs` for article authors
([Article guide](https://developers.google.com/search/docs/appearance/structured-data/article)).
Type: [Person](https://schema.org/Person).

### ProfilePage

Use `ProfilePageNode` on a page that is about one person or organization. Its `MainEntity` must be a Person or
Organization; provide `name`, or `alternateName` if `name` is unavailable.

```csharp title="Author page"
var profile = new ProfilePageNode
{
    Url = "/authors/ada/",
    Name = "Ada Lovelace",
    MainEntity = new PersonNode
    {
        Id = StructuredDataIds.Person(links, "ada"),
        Name = "Ada Lovelace",
        JobTitle = "Editor",
    },
    DateModified = new DateOnly(2026, 12, 3),
};
```

Guide: [Profile page](https://developers.google.com/search/docs/appearance/structured-data/profile-page).
Type: [ProfilePage](https://schema.org/ProfilePage).

### Article, BlogPosting and TechArticle

`ArticleNode.Type` picks the schema.org type: `Article`, `BlogPosting`, `NewsArticle` or `TechArticle`. Google
recommends `author`, `datePublished`, `dateModified`, `headline` and a crawlable `image`, and requires none of them.

<<< @/samples/Bevel.SampleBlog/Pages/PostPage.razor#structured-data-post

> [!NOTE]
> **TechArticle is not a Google Article type.** It is valid schema.org, and Bevel writes it, but
> Google's [Article guide](https://developers.google.com/search/docs/appearance/structured-data/article) does not list it,
> so do not expect an article rich result from it.

Types: [Article](https://schema.org/Article), [BlogPosting](https://schema.org/BlogPosting), [NewsArticle](https://schema.org/NewsArticle), [TechArticle](https://schema.org/TechArticle).

### ProductGroup

`ProductGroupNode` describes a product with variants. Put each variant in `HasVariant` as a `ProductNode`; URLs and
images resolve against the site like any other node. `VariesBy` accepts short names such as `size` or `color` (written
as `https://schema.org/size`) or full http(s) URLs. Each variant is validated with the Product rules (`name` required,
plus any supplied `offers`, `review` or `aggregateRating`). A missing `hasVariant`, `productGroupID` or `variesBy` is a
BEVEL121 warning.

```csharp title="ProductGroup"
var group = new ProductGroupNode
{
    Name = "Shirt",
    ProductGroupId = "SHIRT",
    VariesBy = ["size", "color"],
    HasVariant =
    [
        new ProductNode
        {
            Name = "Shirt S",
            Url = "/shirt?size=s",
            Offers =
            [
                new OfferNode
                {
                    Price = 19m,
                    PriceCurrency = "USD",
                    Availability = OfferAvailability.InStock,
                    PriceValidUntil = new DateOnly(2099, 1, 1),
                },
            ],
        },
    ],
};
```

### CollectionPage, ItemList and ListItem

`CollectionPageNode` takes an `ItemListNode` as `MainEntity`. `ItemListNode.Items` holds `ListItemNode`s; the package
writes `numberOfItems` and a 1-based `position` for every item. A `ListItemNode` can carry a `Name`, a `Url` and a
nested `Item` node.

```csharp title="Collection page"
var collection = new CollectionPageNode
{
    Name = "Posts",
    Url = "/posts/",
    MainEntity = new ItemListNode
    {
        Items =
        [
            new ListItemNode
            {
                Name = "Hello",
                Url = "/posts/hello/",
            },
        ],
    },
};
```

### RawStructuredDataNode

Use `RawStructuredDataNode` for a schema.org type that has no typed node. Set `Type` (empty is a BEVEL120 error and the
node is omitted) and put the fields in `Properties`. `@context` is ignored; `@id` and `@type` keys are a BEVEL120 error,
so use `Id` and `Type`. Nested nodes and `NodeRef`s are written normally, but plain string URLs in `Properties` are not
resolved. `Extra` is merged last and wins over `Properties`.

```csharp title="Raw node"
var raw = new RawStructuredDataNode
{
    Type = "Recipe",
    Properties = new Dictionary<string, object?>
    {
        ["name"] = "Pie",
    },
};
```

### BreadcrumbList

`BreadcrumbNode` needs at least two items. Every item except the last needs a URL. The package writes the `position` of
each item, because JSON-LD arrays are unordered by default.

```csharp title="Breadcrumb"
var crumbs = new BreadcrumbNode
{
    Id = StructuredDataIds.Breadcrumb(links, "/posts/hello/"),
    Items =
    [
        new BreadcrumbItem("Home", "/"),
        new BreadcrumbItem("Posts", "/posts/"),
        new BreadcrumbItem("Hello"),
    ],
};
```

Since January 2025, Google no longer shows breadcrumbs in mobile results. Desktop is unchanged
([Google blog](https://developers.google.com/search/blog/2025/01/simplifying-breadcrumbs)).
Guide: [Breadcrumb](https://developers.google.com/search/docs/appearance/structured-data/breadcrumb).
Type: [BreadcrumbList](https://schema.org/BreadcrumbList).

### Event and Place

Google's event result needs a `name`, a `startDate` and a `location` with a venue `name` and an address. It is for **one
event per page**, and a physical location. Google's event experience requires a physical location; virtual-only events
are not supported. Mixed events can qualify when they include an in-person component. A second Event on a page is warned
with [[BEVEL124]]. Do not emit Events on a schedule or index page.

```csharp title="An event with a venue"
var offset = TimeSpan.FromHours(-4);

var evt = new EventNode
{
    Id = StructuredDataIds.Event(links, "/sessions/keynote/"),
    Name = "Opening keynote",
    StartDate = new DateTimeOffset(2027, 5, 14, 9, 0, 0, offset),
    EndDate = new DateTimeOffset(2027, 5, 14, 10, 0, 0, offset),
    Location = new PlaceNode
    {
        Name = "Main Hall",
        Address = new PostalAddressNode
        {
            StreetAddress = "1 Conference Way",
            AddressLocality = "Brooklyn",
            AddressCountry = "US",
        },
    },
};
```

`AddressText` is a plain-text alternative to `Address` on a `PlaceNode`. `OnlineUrl` and `EventAttendanceMode.Online` or
`Mixed` write a virtual location, but Google's event experience requires a physical location, so virtual-only events are
not supported, and mixed events can qualify when they include an in-person component
([Event guide](https://developers.google.com/search/docs/appearance/structured-data/event)).

Ticket offers use `EventNode.Offers`, a list of `OfferNode`.
See [Commerce](xref:extensions/bevel-structureddata/commerce#event-ticket-offers).
Types: [Event](https://schema.org/Event), [Place](https://schema.org/Place).

## Image from SocialCards

If you use <xref:extensions/bevel-socialcards>, the card for a page can also be the `image` of its article or event. Set
`ImageResolver` once, and pass `Item` on the node.

```csharp title="Program.cs" nocompile
using Bevel.SocialCards;

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "The Bevel Dispatch";
    o.ImageResolver = (services, item) =>
        services.GetRequiredService<SocialCardUrls>().ForItem(item);
});
```

The resolver runs only for an `ArticleNode` or `EventNode` that has no `Images` of its own, and only when you set`Item`.
It can return an absolute URL, a site-relative path or `null`. If it throws, an export fails with a message that names
the exception type, and live pages log a warning and skip the image.

## Extra: properties the nodes lack

Every node has an `Extra` dictionary. Its entries are merged last, so they can add a property or replace one. The keys
`@id` and `@type` are ignored with a warning: set `Id` instead. String values in `Extra` are not URL-checked.

```csharp title="Add a property"
var post = new ArticleNode
{
    Type = ArticleType.BlogPosting,
    Headline = "Hello",
    Extra = new Dictionary<string, object?>
    {
        ["isAccessibleForFree"] = true,
    },
};
```

## Further reading

- [Introduction to structured data](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data),
  Google
- [Article](https://developers.google.com/search/docs/appearance/structured-data/article), [Breadcrumb](https://developers.google.com/search/docs/appearance/structured-data/breadcrumb), [Event](https://developers.google.com/search/docs/appearance/structured-data/event), [Profile page](https://developers.google.com/search/docs/appearance/structured-data/profile-page)
- [JSON-LD 1.1](https://www.w3.org/TR/json-ld11/), W3C
- [Schema.NET](https://github.com/RehanSaeed/Schema.NET)

## Related

- <xref:extensions/bevel-structureddata/setup>
- <xref:extensions/bevel-structureddata/commerce>
- <xref:extensions/bevel-structureddata/validation>
