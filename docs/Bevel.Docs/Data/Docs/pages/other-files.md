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

## Return the right result

`BevelResults` has these helpers:

| Helper                      | Content type                                        |
|-----------------------------|-----------------------------------------------------|
| `Xml(string)`               | `application/xml; charset=utf-8`                    |
| `Json<T>(value)`            | JSON                                                |
| `Text(string, contentType)` | `text/plain; charset=utf-8` unless you pass another |
| `Html(string)`              | `text/html; charset=utf-8`                          |
| `Razor<TComponent>(...)`    | A rendered component                                |

Handlers may also take `HttpContext`, `HttpRequest` and `HttpResponse`. The export runs each handler with its own `GET`
request for the route's path. Anything written directly to the response body becomes the file. The status code and
content type come from the response. Return nothing (or a `Task`) when you write directly.

## Add a sitemap and robots.txt

:since[0.3] Set your public origin, then map both files:

```csharp title="Program.cs"
builder.AddBevel(o =>
{
    o.SiteUrl = "https://you.github.io";   // origin only
    o.PathBase = "/repo";                  // the sub-path, if any
});

var app = builder.Build();

app.MapSitemap(lastModified: item => (item as DocPage)?.Updated);
app.MapRobots(disallow: ["/private"]);
app.MapStatic<PrivatePage>("/private").ExcludeFromSitemap();
```

- `MapSitemap(route = "/sitemap.xml", lastModified = null)` lists HTML routes only: extensionless and `.html` routes,
  shaped like `Links` (output style and path base applied) and made absolute with `SiteUrl`. `lastModified` receives the
  route's item (`null` for single pages) and returns a `DateTimeOffset?` for `<lastmod>`.
- The sitemap skips routes with other extensions (`/rss.xml`, `/calendar.ics`), `/404.html`, routes with
  `ExcludeFromStaticExport()`, and routes with `ExcludeFromSitemap()`. An excluded route is still exported and served.
- `MapRobots(route = "/robots.txt", sitemapRoute = "/sitemap.xml", disallow = null)` writes `User-agent: *`, one
  `Disallow:` line per path (the path base is added), and a `Sitemap:` line when `SiteUrl` is set. Pass
  `sitemapRoute: null` to omit it. No `disallow` entries means everything is allowed.
- `MapRobots(robots => ...)` builds `robots.txt` with a fluent builder (route is an optional second argument). The
  callback runs once when the route is mapped, and output follows call order:

  ```csharp
  app.MapRobots(robots => robots
      .Comment("Crawl rules")
      .Agent("Googlebot", a => a
          .Disallow("/private")
          .Allow("/private/ok")
          .CrawlDelay(5))
      .AllowAll("Bingbot")   // no agents means "*"
      .DisallowAll("BadBot")
      .Sitemap("/news.xml")  // or an absolute https:// URL
      .DefaultSitemap("/sitemap.xml")); // or .NoDefaultSitemap()
  ```

  Paths get the path base. The default `/sitemap.xml` line and relative sitemaps need `SiteUrl`; absolute sitemap URLs
  are always written. Duplicate sitemaps are written once. With no agent group, it writes `User-agent: *` / `Disallow:`.
- `MapSitemap` throws if `SiteUrl` is not set.
- For RSS, Atom and JSON Feed, use the optional Bevel.Feeds package instead of writing the XML yourself.
  See <xref:extensions/bevel-feeds>.

> [!NOTE]
> The sitemap follows <xref:BevelOptions.TrailingSlash> :since[0.11]. With the default, URLs have no trailing slash and
> match what `Links.To` returns. With `Always`, they end in `/`. The `trailingSlash:` parameter overrides the option:
> `true` adds the slash for `DirectoryIndex` (ignored for `FlatHtml`), `false` never adds it.
> See <xref:pages/links#choose-a-trailing-slash-policy>.

If you need a different format, write your own handler. See <xref:pages/route-metadata> for a sitemap built by hand.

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

Bevel does not ship a search index. Write one as a handler (a JSON file) or run an indexer after export.
See <xref:deploy/exporting#run-steps-after-the-export>.

## Render a Razor component as text or XML

Pass a content type to `BevelResults.Razor` to render a component as a non-HTML file. Put the extension in the route so
the export writes the right file name.

```csharp
app.MapStatic("/llms.txt", (ISiteData data) =>
    BevelResults.Razor<LlmsTxt>(
        new { Pages = data.Pages },
        "text/plain; charset=utf-8"));

app.MapStatic("/feed.xml", () =>
    BevelResults.Razor<FeedXml>(
        null,
        "application/xml; charset=utf-8"));
```

For a non-HTML result Bevel skips <xref:BevelOptions.DefaultLayout>, the doctype, HTML link rewriting, and the DevTools
toolbar, and leaves the route out of `MapSitemap`. An explicit `@layout` on the component still applies. Output is UTF-8
without a BOM.

Razor HTML-encodes everything it writes, so `&` becomes `&amp;` and `<` becomes `&lt;`:

- **Plain text:** write raw values with `@((MarkupString)value)`.
- **JSON:** serialize with `JsonSerializer.Serialize` and write the result as a `MarkupString`.
- **XML:** the encoding is usually what you want for text nodes. Emit the XML declaration and any markup you build
  yourself through a `MarkupString`, because Razor cannot parse `<?xml ... ?>`.

Whitespace between Razor lines is output as written, so keep the component's text flush left and avoid trailing blank
lines when the format is whitespace-sensitive. `IBevelPageContext.PageType` is set for these results as well.

## Related

- <xref:pages/route-metadata>
- <xref:pages/links>
- <xref:deploy/exporting>
