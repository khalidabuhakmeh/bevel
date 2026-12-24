---
title: Link between pages
description: Build URLs from your routes with ISiteLinks. Learn output styles, path bases, Links.Route, and the CS8974 gotcha.
order: 4
since: "0.1"
---

Build every link from your routes, not from strings. If a route changes, the links follow, and a link to a missing page
fails the export.

```razor title="Components/MainLayout.razor" nocompile
@inject ISiteLinks Links

<link rel="stylesheet" href="@Links.Asset("/css/site.css")" />
<a href="@(Links.To<AboutPage>())">About</a>
<a href="@Links.To(post)">Read</a>
```

<Screenshot Src="/img/pages/url-shaping-light.png" Dark="/img/pages/url-shaping-dark.png" Alt="Diagram showing ISiteLinks calls (Links.To, Links.Asset with leading slash, and Links.AbsoluteUrl) expanding to PathBase-prefixed, paged, and absolute URLs." Caption="ISiteLinks shapes every route, asset, paged link, and absolute URL from one configuration." />

## Choose the right method

| Method                         | Use it for                                 | Example                                      |
|--------------------------------|--------------------------------------------|----------------------------------------------|
| `Links.To(item)`               | The page of one item.                      | `Links.To(post)`                             |
| `Links.To<TPage>(new { ... })` | A page by type and route values.           | `Links.To<PostPage>(new { Slug = "hello" })` |
| `Links.To<TPage>()`            | A page with no tokens.                     | `Links.To<AboutPage>()`                      |
| `Links.Asset(path)`            | A file in `wwwroot`.                       | `Links.Asset("/css/site.css")`               |
| `Links.Route(route)`           | A single-route mapping that is not a page. | `Links.Route("/calendar.ics")`               |

`Links.Route` throws and lists the known routes when you name a route that is not mapped. It also throws during an
export when the route is excluded from the export. Routes with tokens are not matched, so use `To(...)` for those.

The conference layout builds its navigation from the routes. `Links.Route` points at the calendar feed, which
`MapStatic` maps without a page:

<<< @/samples/Bevel.Conference/Program.cs#ics-route title="Program.cs"

<<< @/samples/Bevel.Conference/Components/MainLayout.razor#nav title="Components/MainLayout.razor"

## Fix error CS8974

Razor can misread a generic call in an attribute. Wrap the call in parentheses:

```razor title="Components/MainLayout.razor" nocompile
@* Fails with CS8974 *@
<a href="@Links.To<HomePage>()">Home</a>

@* Works *@
<a href="@(Links.To<HomePage>())">Home</a>
```

The same applies to any `Links.To<TPage>(...)` in an attribute. Calls without a generic argument, such as
`@Links.To(post)`, do not need parentheses.

## Choose an output style

`BevelOptions.OutputStyle` decides how routes map to files. Links follow it.

| Style                      | Route `/about`     | Link          |
|----------------------------|--------------------|---------------|
| `DirectoryIndex` (default) | `about/index.html` | `/about`      |
| `FlatHtml`                 | `about.html`       | `/about.html` |

```csharp title="Program.cs" nocompile
var builder = WebApplication.CreateBuilder(args);
builder.AddBevel(options =>
{
    options.OutputStyle = BevelOutputStyle.FlatHtml;
});
```

The root and routes that already have an extension (`/rss.xml`) do not change. In `FlatHtml` mode the live app also
serves the `.html` URLs. See <xref:BevelOptions.OutputStyle>.

## Choose a trailing slash policy

:since[0.11] `BevelOptions.TrailingSlash` decides whether page links end in `/`. See <xref:BevelOptions.TrailingSlash>.

| Value     | Links     | Other form of the URL                                |
|-----------|-----------|------------------------------------------------------|
| `Default` | No slash. | Both `/about` and `/about/` return 200. No redirect. |
| `Never`   | No slash. | `/about/` gets a 301 to `/about`.                    |
| `Always`  | Slash.    | `/about` gets a 301 to `/about/`.                    |

What a route becomes, by output style:

| Route          | `DirectoryIndex`, `Default` or `Never` | `DirectoryIndex`, `Always` | `FlatHtml`, `Default` or `Never` |
|----------------|----------------------------------------|----------------------------|----------------------------------|
| `/`            | `/`                                    | `/`                        | `/`                              |
| `/posts/first` | `/posts/first`                         | `/posts/first/`            | `/posts/first.html`              |
| `/rss.xml`     | `/rss.xml`                             | `/rss.xml`                 | `/rss.xml`                       |

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.TrailingSlash = BevelTrailingSlash.Always;
});
```

- The root and routes with an extension (`/rss.xml`, `/404.html`) never change. `Links.Asset` never changes.
- `Always` needs `DirectoryIndex`. With `FlatHtml`, the app fails at startup with [[BEVEL137]].
- The sitemap follows the option. See <xref:pages/other-files>.
- `RewriteHtmlLinks` only adds the path base; it does not add or remove slashes.
- Redirects apply to Bevel page components on `GET`/`HEAD` (after authorization, preserving `PathBase` and query
  strings), never during export. Shape links without redirecting by setting `RedirectToCanonicalSlash`:

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.TrailingSlash = BevelTrailingSlash.Always;
    options.RedirectToCanonicalSlash = false;
});
```

Pick the form your host already uses. See <xref:deploy/other-hosts#trailing-slashes>.

## Links under a path base

When you set <xref:BevelOptions.PathBase>, `Links.To(...)`, `Links.Asset(...)` and `Links.Route(...)` add it.
`/css/site.css` becomes `/repo/css/site.css`. Absolute URLs are left alone.

Hand-written `href="/about"` in your markup is **not** rewritten. Use `Links.To`, `Links.Route` or `Links.Asset`, or
turn on `RewriteHtmlLinks` :since[0.3] for HTML you do not control. A `<base href>` element does not help: it only
changes how *relative* URLs resolve, and a root-relative `href="/about"` ignores it.

## Rewrite links in HTML you cannot change

:since[0.3] Markdown rendered to a `MarkupString` has no `Links` calls. Turn on `RewriteHtmlLinks` alongside `PathBase` and Bevel prefixes root-relative links for you:

```csharp title="Program.cs" nocompile
builder.AddBevel(o =>
{
    o.PathBase = builder.Environment.IsDevelopment()
        ? ""
        : "/repo";
    o.RewriteHtmlLinks = true;
});
```

Root-relative URLs get prefixed while external URLs and fragments stay untouched:

```html diff title="Rendered HTML"
- <a href="/content/intro/">Intro</a>
+ <a href="/repo/content/intro/">Intro</a>
  <a href="https://example.com">External</a>
  <a href="#top">Jump to top</a>
```

- It changes `href`, `src`, `srcset`, `action`, and `poster` values that start with one `/`.
- It leaves absolute URLs, `//cdn` URLs, `#fragments`, `mailto:`, relative links, and values already under `PathBase`.
- It skips text inside `script`, `style`, `textarea`, comments, and escaped code.
- It is safe to run twice — nothing gets a double prefix.
- A route that genuinely begins with `PathBase` looks already prefixed and is skipped.

To rewrite a single string in C#:

```csharp title="Services/HtmlHelper.cs" nocompile
var rewritten = links.RewriteHtmlLinks(html);
```

## Make a link absolute

:since[0.3] Set `BevelOptions.SiteUrl` to your public origin, then call `Links.AbsoluteUrl` on a URL you built with
`To`, `Route` or `Asset`:

```csharp title="Program.cs" nocompile
builder.AddBevel(o =>
{
    o.SiteUrl = "https://you.github.io";
    o.PathBase = "/repo";
});
```

```razor title="Pages/GuidePage.razor" nocompile
@inject ISiteLinks Links

@* https://you.github.io/repo/guide/x *@
<link rel="canonical"
      href="@Links.AbsoluteUrl(Links.To(Guide))" />
```

`SiteUrl` keeps only the scheme, host and port. A path is ignored, because the sub-path is `PathBase`. `AbsoluteUrl`
throws when `SiteUrl` is not set.

## Fingerprint static assets

:since[0.17] Turn on <xref:BevelOptions.Fingerprinting> to append a content hash (`{name}.{hash}.{ext}`) to CSS, JS, and font files on export. `Links.Asset(...)` resolves to the hashed URL automatically, while `Development` stays unhashed so edits reload without URL churn.

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.Fingerprinting.Enabled = true;
});
```

- `HashLength` sets the hex prefix length (`6` to `32`, default `8`).
- `RewriteCssUrls` (default `true`) updates local `url(...)` references in CSS before hashing the stylesheet, so font changes bust the CSS hash too.
- `KeepUnfingerprinted` (default `false`) keeps original files alongside hashed copies for separate `OutputPath` exports. In-place `wwwroot` exports always leave your source files untouched.
- `Include` defaults to CSS, JS, `.mjs`, `.woff2`, and `.woff`. `Exclude` defaults to `sw.js`, `service-worker.js`, `pagefind/**`, and `.well-known/**`.
- Call `.FingerprintAsset()` on a custom `MapStatic` route to render and hash it before Razor pages run. `Bevel.Minify` routes do this automatically while still honoring `Include` and `Exclude`.
- When `RewriteHtmlLinks` is enabled, Bevel fingerprints matching URLs inside raw HTML as well (with or without `PathBase`).
- Bevel records the map under `fingerprints` in `.bevel-output.json` for stale-hash cleanup and non-Development live serving.

## Related

- <xref:deploy/sub-paths>
- <xref:pages/page-per-item>
- <xref:pages/other-files>
