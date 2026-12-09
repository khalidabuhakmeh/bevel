# Bevel.Feeds

> **Preview (pre-1.0):** the public API may change.

RSS 2.0, Atom and JSON Feed 1.1 for [Bevel](https://khalidabuhakmeh.github.io/bevel/) sites. Describe the feed once and map it to any of the three formats. Output is deterministic (UTF-8 without BOM, fixed element order, culture-invariant, no "now" timestamps), so exports hash the same on every build.

```bash
dotnet add package Bevel.Feeds
```

Feeds need absolute URLs, so set `BevelOptions.SiteUrl` (and `PathBase` for a project site), as `MapSitemap` does.

## Use it

Each extension takes a route and a function that builds a `BevelFeed` from services at request or export time. You own the ordering and the filtering (drafts, sorting); `MaxItems` only takes the first N.

```csharp
app.MapRssFeed("/rss.xml", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
    var links = sp.GetRequiredService<ISiteLinks>();
    return new BevelFeed(data.Site.Title, data.Posts.OrderByDescending(p => p.Date).Select(p =>
        new BevelFeedItem(links.To(p), p.Title)
        {
            Summary = p.Summary,
            Published = p.Date,
            ContentHtml = p.Html
        }))
    {
        Description = data.Site.Description,
        MaxItems = 20
    };
});
```

Atom and JSON Feed use the same model:

```csharp
app.MapAtomFeed("/atom.xml", sp => BuildFeed(sp));
app.MapJsonFeed("/feed.json", sp => BuildFeed(sp));
```

| Method | Content type |
| --- | --- |
| `MapRssFeed` | `application/rss+xml; charset=utf-8` |
| `MapAtomFeed` | `application/atom+xml; charset=utf-8` |
| `MapJsonFeed` | `application/feed+json; charset=utf-8` |

Prefer routes with an extension (`/rss.xml`, `/atom.xml`, `/feed.json`) so the export writes a file with that name. The methods return a `RouteHandlerBuilder`, so `ExcludeFromStaticExport()` and other conventions work. Feeds are never listed in the sitemap.

## The URL rule

Item URLs (and `Link`, `ImageUrl`, author URLs, enclosure URLs) are either:

- an absolute `http(s)` URL, used as is; or
- a root-relative URL, treated as the **output** of `links.To(...)`, `links.Route(...)` or `links.Asset(...)`. The path base is already in it, so the package only prepends `SiteUrl` and never adds the path base again.

Do not pass a raw `"/posts/a"` on a site with a `PathBase`; pass `links.To(post)` or `links.Asset("/posts/a")`. Root-relative links inside `ContentHtml` are not rewritten; run the HTML through `links.RewriteHtmlLinks` yourself if needed.

The feed's own URL (`atom:link rel="self"`, JSON `feed_url`, default Atom `id`) comes from the mapped route.

## Advertise the feed

Add a `<link rel="alternate">` to your layout's `<head>`:

```razor
<link rel="alternate" type="application/rss+xml" title="My Blog" href="@Links.Asset("/rss.xml")" />
<link rel="alternate" type="application/atom+xml" title="My Blog" href="@Links.Asset("/atom.xml")" />
<link rel="alternate" type="application/feed+json" title="My Blog" href="@Links.Asset("/feed.json")" />
```

## What it does

- **RSS 2.0:** `title`, `link`, `description` (defaults to the title), `atom:link rel="self"`, `language`, `managingEditor` (first feed author with a plausible email), `lastBuildDate`, `image`; items get `guid` (`isPermaLink="true"` only when the id is the URL), `pubDate`, `description`, `content:encoded`, `category`, `author` (only when the author has a plausible `local@domain` email, as the spec requires; otherwise omitted, never an error) and `enclosure`.
- **Atom:** `id`, `title`, `updated`, self and alternate links, `subtitle`, `logo`; entries get `id`, `title`, `updated` (`Updated`, else `Published`, else the feed's), `published`, `summary`, `content type="html"`, `category`, `author` and enclosure links. If neither the feed nor every entry has an author, the feed author is the feed title (RFC 4287).
- **JSON Feed 1.1:** `version`, `title`, `home_page_url`, `feed_url`, `description`, `icon`, `language`, `authors`; items get `id`, `url`, `title`, `content_html` or `content_text` (summary, then title), `summary`, `image`, `date_published`, `date_modified`, `authors`, `tags` and `attachments`.
- **Dates:** normalized to UTC and whole seconds (RFC 822 for RSS, RFC 3339 for Atom and JSON).
- **Feed `Updated`:** `BevelFeed.Updated`, else the latest item `Updated`/`Published`.

## When it fails

The request (live) or the export (static) throws an `InvalidOperationException` naming the feed route when:

- `BevelOptions.SiteUrl` is not set;
- the feed `Title`, an item `Url` or an item `Title` is empty;
- a URL is not an absolute `http(s)` URL or a root-relative URL (`javascript:` and `//host` are rejected);
- `MaxItems` is below 1, an enclosure `Length` is negative, or two items share an id;
- an Atom feed has no `Updated` and no dated item (Atom requires `updated`, and a made-up date would be wrong).

Mapping with a null delegate, a null builder or an empty route throws at map time. No new `BEVEL` diagnostic codes are used.

## Not included

Podcast/iTunes and Media RSS tags, other XML namespaces, WebSub, feed pagination, stylesheets and automatic HTML-to-text summaries.
