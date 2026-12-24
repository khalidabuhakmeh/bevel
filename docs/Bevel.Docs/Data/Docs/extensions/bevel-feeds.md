---
title: Bevel.Feeds
description: Publish RSS 2.0, Atom and JSON Feed 1.1 from your site data with the optional Bevel.Feeds package and three Map methods.
order: 10
since: "0.13"
---

Use Bevel.Feeds when readers should follow your site in a feed reader. You describe the feed once and map it to RSS,
Atom, or JSON Feed. The output is the same on every build, so exports hash the same.

```bash title="Terminal"
dotnet add package Bevel.Feeds
```

Feeds need absolute URLs, so set `BevelOptions.SiteUrl` (and `PathBase` for a project site), the same as for
`MapSitemap`. See <xref:pages/other-files>.

<Screenshot Src="/img/bevel-feeds/feeds-fanout-light.png" Dark="/img/bevel-feeds/feeds-fanout-dark.png" Alt="Diagram showing one BevelFeed instance with MaxItems emitting /rss.xml as RSS 2.0, /atom.xml as Atom 1.0, and /feed.json as JSON Feed." Caption="One BevelFeed generates RSS 2.0, Atom 1.0, and JSON Feed from the same data." />

## Map a feed

Each method takes a route and a function that builds a `BevelFeed` from services. You own the ordering and the
filtering, such as drafts and sorting. `MaxItems` only takes the first N items.

```csharp title="Program.cs" nocompile
using Bevel;

app.MapRssFeed("/rss.xml", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
    var links = sp.GetRequiredService<ISiteLinks>();
    return new BevelFeed(data.Site.Title, data.Posts
        .OrderByDescending(p => p.Date)
        .Select(p => new BevelFeedItem(links.To(p), p.Title)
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

Atom and JSON Feed use the same `BevelFeed` helper:

```csharp title="Program.cs" nocompile
static BevelFeed BuildFeed(IServiceProvider sp)
{
    var data = sp.GetRequiredService<ISiteData>();
    var links = sp.GetRequiredService<ISiteLinks>();
    return new BevelFeed(data.Site.Title, data.Posts
        .OrderByDescending(p => p.Date)
        .Select(p => new BevelFeedItem(links.To(p), p.Title)
        {
            Summary = p.Summary,
            Published = p.Date
        }));
}

app.MapAtomFeed("/atom.xml", BuildFeed);
app.MapJsonFeed("/feed.json", BuildFeed);
```

A single feed model produces clean, deterministic output such as:

```json title="feed.json (excerpt)"
{
  "version": "https://jsonfeed.org/version/1.1",
  "title": "My Blog",
  "home_page_url": "https://example.com/",
  "items": [
    {
      "id": "https://example.com/posts/hello",
      "url": "https://example.com/posts/hello",
      "title": "Hello"
    }
  ]
}
```

| Method        | Content type                           |
|---------------|----------------------------------------|
| `MapRssFeed`  | `application/rss+xml; charset=utf-8`   |
| `MapAtomFeed` | `application/atom+xml; charset=utf-8`  |
| `MapJsonFeed` | `application/feed+json; charset=utf-8` |

Use a route with an extension so the export writes a file with that name. The methods return a `RouteHandlerBuilder`, so
`ExcludeFromStaticExport()` works. The sitemap never lists feeds.

## How URLs are resolved

Item URLs, `Link`, `ImageUrl`, author URLs and enclosure URLs accept two forms:

- An absolute `http(s)` URL. Bevel uses it as is.
- A root-relative URL. Bevel treats it as the output of `links.To(...)`, `links.Route(...)` or `links.Asset(...)`. The
  path base is already in it, so Bevel only adds `SiteUrl`. It never adds the path base twice.

On a site with a `PathBase`, do not pass a raw `"/posts/a"`. Pass `links.To(post)` or `links.Asset("/posts/a")`. Links
inside `ContentHtml` are not rewritten. See [Include the full post](#include-the-full-post). The feed's own URL comes
from the mapped route.

## Include the full post

A feed item can carry the whole post, not just a summary. Set `ContentHtml` and Bevel.Feeds writes it as
`content:encoded` (RSS), `content type="html"` (Atom) or `content_html` (JSON Feed).

If your records keep raw Markdown, render it in the feed function with `IBevelMarkdown` from Bevel.Markdown. A
configuration value keeps it opt-in:

```csharp title="Program.cs" nocompile
using Bevel.Markdown;

var fullContent =
    app.Configuration.GetValue("Feed:FullContent", false);

app.MapRssFeed("/rss.xml", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
    var links = sp.GetRequiredService<ISiteLinks>();
    var markdown = sp.GetRequiredService<IBevelMarkdown>();
    return new BevelFeed(data.Site.Title, data.Posts
        .OrderByDescending(p => p.Date)
        .Select(p => new BevelFeedItem(links.To(p), p.Title)
        {
            Summary = p.Summary,
            Published = p.Date,
            ContentHtml = fullContent
                ? markdown.Render(p.RawMarkdown).Html
                : null
        }));
});
```

Turn it on for one export with an environment variable, or set `"Feed": { "FullContent": true }` in `appsettings.json`:

```bash title="Terminal"
Feed__FullContent=true dotnet run -c Release -- --bevel-build
```

Because you build the HTML, you can change it before you set `ContentHtml`. Keep these in mind:

- Feed readers need absolute URLs. Bevel.Feeds does not rewrite links inside `ContentHtml`.
  `Render(markdown, assetBase)` prefixes relative URLs such as `images/a.png`, but it leaves root-relative URLs
  (`/images/a.png`) and URLs inside raw HTML alone. If your posts use those, rewrite them yourself.
  See <xref:extensions/bevel-markdown/service>.
- `Render` leaves Markdown components out of `Html`, so the feed gets the post without them.
  See <xref:extensions/bevel-markdown/markdown-components>.
- `Render` does not build responsive images. Images stay plain `<img>` tags, which feed readers handle well.
- Full posts make the feed larger. Use `MaxItems` to cap it.

## Advertise the feed

You write the `<link rel="alternate">` in your layout's `<head>`. There is no component for it.

```razor title="MainLayout.razor"
<link rel="alternate"
      type="application/rss+xml"
      title="My Blog"
      href="@Links.Asset("/rss.xml")" />
<link rel="alternate"
      type="application/atom+xml"
      title="My Blog"
      href="@Links.Asset("/atom.xml")" />
<link rel="alternate"
      type="application/feed+json"
      title="My Blog"
      href="@Links.Asset("/feed.json")" />
```

## Field mapping

| Model              | RSS 2.0                                | Atom                  | JSON Feed 1.1    |
|--------------------|----------------------------------------|-----------------------|------------------|
| `Title`            | `title`                                | `title`               | `title`          |
| `Description`      | `description` (defaults to the title)  | `subtitle`            | `description`    |
| `Link`             | `link`                                 | alternate link        | `home_page_url`  |
| `Language`         | `language`                             | none                  | `language`       |
| `Authors`          | `managingEditor` (first with an email) | `author`              | `authors`        |
| `Updated`          | `lastBuildDate`                        | `updated`             | none             |
| `ImageUrl`         | `image`                                | `logo`                | `icon`           |
| Item `Url`         | `link`                                 | alternate link        | `url`            |
| Item `Id`          | `guid`                                 | `id`                  | `id`             |
| Item `Summary`     | `description`                          | `summary`             | `summary`        |
| Item `ContentHtml` | `content:encoded`                      | `content type="html"` | `content_html`   |
| Item `Published`   | `pubDate`                              | `published`           | `date_published` |
| Item `Updated`     | none                                   | `updated`             | `date_modified`  |
| Item `Categories`  | `category`                             | `category`            | `tags`           |
| Item `Enclosure`   | `enclosure`                            | enclosure link        | `attachments`    |

The item `Id` defaults to its absolute URL. In RSS, `isPermaLink` is `true` only when the id is the URL. Dates are
normalized to UTC and whole seconds. JSON Feed uses `content_text` (the summary, then the title) when there is no HTML.

## When it fails

The request, or the export, throws an `InvalidOperationException` that names the feed route when:

- `BevelOptions.SiteUrl` is not set.
- The feed title, an item URL, or an item title is empty.
- A URL is not absolute `http(s)` or root-relative. `javascript:` and `//host` are rejected.
- `MaxItems` is below 1, an enclosure length is negative, or two items share an id.
- An Atom feed has no `Updated` and no dated item. Atom requires `updated`, and Bevel never makes up a date.

An RSS author without a plausible email is left out of the item. Omitting the author is not an error. An Atom feed with no authors uses
the feed title as its author, as RFC 4287 requires. Calling a Map method with a null delegate or an empty route throws
when you map it. Bevel.Feeds adds no `BEVEL` diagnostic codes.

## Not in v1

- Podcast, iTunes and Media RSS tags, and other XML namespaces.
- WebSub, feed pagination and stylesheets.
- Automatic HTML-to-text summaries and sorting.
- Rewriting links inside `ContentHtml` to absolute URLs.
- A Razor component for the head link.

## Related

- <xref:pages/other-files>
- <xref:deploy/sub-paths>
- <xref:extensions/bevel-markdown/service>
