---
title: RSS, sitemaps and other files
description: Export RSS, JSON, sitemaps, robots.txt and calendar files as routes with BevelResults, and set their content types.
order: 7
since: "0.1"
---

Not every output is a page. Use these routes for the feed, sitemap, robots file or calendar your site publishes next to
its HTML.

```csharp title="Program.cs"
app.MapStatic(
    "/humans.txt",
    () => BevelResults.Text("Built with Bevel.\n"));

app.MapSitemap();   // /sitemap.xml
app.MapRobots();    // /robots.txt
```

`MapStatic(pattern, handler)` takes a Minimal API handler that returns an `IResult`. Bevel exports the response as a
file. Use it for XML, JSON, text, or any text format.

## Pick the right approach

| Output | Use |
| --- | --- |
| `sitemap.xml` / `robots.txt` | `app.MapSitemap()` / `app.MapRobots()` (built in) |
| RSS, Atom, or JSON Feed | <xref:extensions/bevel-feeds> |
| Full-text client-side search | <xref:extensions/bevel-pagefind> |
| Custom JSON, XML, text, or `.ics` | `BevelResults.Text` / `Json` / `Xml` |
| Structured template output (`llms.txt`) | `BevelResults.Razor<T>` |

## Return the right result

`BevelResults` has these helpers:

| Helper                      | Content type                                        |
|-----------------------------|-----------------------------------------------------|
| `Xml(string)`               | `application/xml; charset=utf-8`                    |
| `Json<T>(value)`            | JSON                                                |
| `Text(string, contentType)` | `text/plain; charset=utf-8` unless you pass another |
| `Html(string)`              | `text/html; charset=utf-8`                          |
| `Razor<TComponent>(...)`    | A rendered component                                |

Handlers may also inject `HttpContext`, `HttpRequest`, and `HttpResponse`. Return `Task` (nothing) when writing straight to the response stream:

```csharp title="Program.cs" nocompile
app.MapStatic("/health.txt", async (HttpResponse response) =>
{
    response.ContentType = "text/plain; charset=utf-8";
    await response.WriteAsync("ok\n");
});
```

## Add a sitemap and robots.txt

:since[0.3] Set `SiteUrl`, then map both files in `Program.cs`:

```csharp title="Program.cs"
builder.AddBevel(o =>
{
    o.SiteUrl = "https://you.github.io";   // origin only
    o.PathBase = "/repo";                  // sub-path, if any
});

var app = builder.Build();

app.MapSitemap(lastModified: item => (item as DocPage)?.Updated);
app.MapRobots(disallow: ["/private"]);
app.MapStatic<PrivatePage>("/private").ExcludeFromSitemap();
```

### Sitemap

`MapSitemap(route = "/sitemap.xml", lastModified = null)` lists HTML routes only, shaped like `Links` (output style and `PathBase` applied) and made absolute with `SiteUrl` (throws if `SiteUrl` is unset):

- `lastModified` receives the route's item (`null` for single pages) and returns `DateTimeOffset?` for `<lastmod>`.
- Non-HTML routes (`/rss.xml`, `/calendar.ics`), `/404.html`, `ExcludeFromStaticExport()`, and `ExcludeFromSitemap()` are skipped.
- Follows <xref:BevelOptions.TrailingSlash> :since[0.11]; override per call with `trailingSlash: true` or `false`.

### robots.txt

`MapRobots(route = "/robots.txt", sitemapRoute = "/sitemap.xml", disallow = null)` writes `User-agent: *`, each `Disallow:` rule with `PathBase`, and a `Sitemap:` line when `SiteUrl` is set. Pass `sitemapRoute: null` to omit the sitemap line.

For custom per-bot rules, use the fluent builder :since[0.11]:

```csharp title="Program.cs" nocompile
app.MapRobots(robots => robots
    .Comment("Crawl rules")
    .Agent("Googlebot", a => a
        .Disallow("/private")
        .Allow("/private/ok")
        .CrawlDelay(5))
    .AllowAll("Bingbot")
    .DisallowAll("BadBot")
    .Sitemap("/news.xml")
    .DefaultSitemap("/sitemap.xml"));
```

The handler emits:

```text
# Crawl rules
User-agent: Googlebot
Disallow: /repo/private
Allow: /repo/private/ok
Crawl-delay: 5

User-agent: Bingbot
Disallow:

User-agent: BadBot
Disallow: /

Sitemap: https://you.github.io/repo/news.xml
Sitemap: https://you.github.io/repo/sitemap.xml
```

For RSS, Atom, and JSON Feed, use <xref:extensions/bevel-feeds> instead of hand-writing XML. For a custom sitemap format, see <xref:pages/route-metadata>.

## Structured data

<Since Version="0.7" />

A sitemap lists your pages. To describe what each page is (an article, an event, a breadcrumb trail), add the opt-in
`Bevel.StructuredData` package. See <xref:extensions/bevel-structureddata>.

## Export a calendar or other non-HTML file

The file name in the route decides the exported file:

<<< @/samples/Bevel.Conference/Program.cs#ics-route

Bevel exports the response bytes unchanged to `calendar.ics`. Text is UTF-8 without a byte order mark. The content type
goes into `.bevel-output.json` and into `BevelExportedFile.ContentType` :since[0.3]. In Production, Bevel serves the
exported file with that content type.

Link to it with `Links.Route`, which adds the path base and fails the export if the route is missing:

<<< @/samples/Bevel.Conference/Components/MainLayout.razor#nav

The sample builds the calendar text itself. See `CalendarFeed.Build` in the Conference sample:

<<< @/samples/Bevel.Conference/CalendarFeed.cs#ics-build

> [!TIP]
> Static hosts guess content types from the file extension. Use common extensions (`.xml`, `.json`, `.ics`, `.txt`) so
> every host sends the right type.

## Search indexes

Use the optional <xref:extensions/bevel-pagefind> package to generate a client-side full-text search index during export. To build a custom JSON index instead, write a route handler or run a step after export (<xref:recipes/search-index>).

## Render a Razor component as text or XML

Pass a content type to `BevelResults.Razor` to render a component as a non-HTML file. Put the extension in the route so
the export writes the right file name.

```csharp title="Program.cs" nocompile
app.MapStatic("/llms.txt", (ISiteData data) =>
    BevelResults.Razor<LlmsTxt>(
        new { Pages = data.Pages },
        "text/plain; charset=utf-8"));
```

```razor title="Pages/LlmsTxt.razor"
@inject ISiteData Data
@inject ISiteLinks Links
# @Data.Site.Title

@foreach (var p in Pages)
{
@:- [@((MarkupString)p.Title)](@Links.AbsoluteUrl(Links.To(p)))
}

@code {
    [Parameter, EditorRequired]
    public IReadOnlyList<DocPage> Pages { get; set; } = [];
}
```

For a non-HTML result Bevel skips <xref:BevelOptions.DefaultLayout>, the doctype, HTML link rewriting, and the DevTools
toolbar, and leaves the route out of `MapSitemap`. An explicit `@layout` on the component still applies. Output is UTF-8
without a BOM.

- Razor HTML-encodes output by default. Wrap unencoded plain text or serialized JSON in `@((MarkupString)value)`.
- For XML, emit `<?xml version="1.0" encoding="utf-8"?>` through a `MarkupString` because Razor cannot parse XML declarations directly.
- Keep text flush left to avoid unwanted leading whitespace.

## Related

- <xref:pages/route-metadata>
- <xref:pages/links>
- <xref:deploy/exporting>
- <xref:recipes/seo>
