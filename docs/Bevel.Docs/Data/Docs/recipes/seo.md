---
title: Technical SEO for Bevel sites
seoTitle: "Technical SEO for ASP.NET Core Static Sites | Bevel"
description: Wire canonical links, sitemaps, robots.txt, JSON-LD, social cards, responsive images, minification, and static host redirects in one Bevel setup.
order: 11
since: "0.15"
---

Combine Bevel's built-in URL, sitemap, and robots helpers with its
optional SEO packages and host redirect files in one setup. You keep
every tag, image variant, and schema check inside your ASP.NET Core
project.

```csharp title="Program.cs"
builder.AddBevel(o =>
{
    o.SiteUrl = "https://example.com";
    o.TrailingSlash = BevelTrailingSlash.Always;
});

var app = builder.Build();
app.MapSitemap();
app.MapRobots();
```

Use this recipe to wire canonical links, crawl files, structured
data, social cards, optimized assets, and host redirects in one
ASP.NET Core project.

## Set canonical URLs and page metadata

Set <xref:BevelOptions.SiteUrl> to your production origin (scheme
and host only) so sitemaps, Open Graph URLs, JSON-LD, and canonical
links emit absolute HTTPS addresses. Match
<xref:BevelOptions.TrailingSlash> to your static host so links and
sitemaps match your host without extra 301 redirects (see
<xref:deploy/other-hosts#trailing-slashes>).

Create a shared head component that renders `<title>`, meta
description, and `<link rel="canonical">` from `ISiteLinks`:

```razor title="Components/SeoHead.razor"
@inject ISiteLinks Links

<title>@Title</title>
<meta name="description" content="@Description" />
<link rel="canonical" href="@Canonical" />

@code {
    [Parameter, EditorRequired]
    public string Title { get; set; } = default!;

    [Parameter, EditorRequired]
    public string Description { get; set; } = default!;

    [Parameter, EditorRequired]
    public string Url { get; set; } = default!;

    private string Canonical =>
        Links.AbsoluteUrl(Links.Asset(Url));
}
```

Give each page a unique `<title>` (50 to 60 characters) and meta
description (70 to 160 characters).

## Export sitemap.xml and robots.txt

Call `MapSitemap` and `MapRobots` to export crawl discovery files
next to your HTML. Pass `lastModified` to emit `<lastmod>` entries
and call `.ExcludeFromSitemap()` on utility or private routes.

```csharp title="Program.cs" nocompile
app.MapSitemap(
    lastModified: item => (item as Post)?.Updated);

app.MapRobots(robots => robots
    .Agent("*", a => a.Disallow("/private"))
    .DefaultSitemap("/sitemap.xml"));

app.MapStatic<NotFoundPage>("/404.html");
app.MapStatic<ThankYouPage>("/thanks").ExcludeFromSitemap();
```

`MapSitemap` skips `/404.html`, non-HTML routes, and anything marked
`ExcludeFromSitemap()`. See <xref:pages/other-files> for custom
feeds and other exported files.

## Add validated JSON-LD and social cards

Use <xref:extensions/bevel-structureddata> for typed schema.org
JSON-LD that validates every exported HTML page, and
<xref:extensions/bevel-socialcards> for build-time 1200 × 630 Open
Graph PNG images. Before you ship, preview your cards in the
<xref:extensions/bevel-socialcards/builder> and inspect your entity
graph in the <xref:extensions/bevel-structureddata/visualizer>.

```bash title="Terminal"
dotnet add package Bevel.StructuredData
dotnet add package Bevel.SocialCards
```

Register both packages in `Program.cs` and map one card per item:

```csharp title="Program.cs" nocompile
using Bevel.SocialCards;
using Bevel.StructuredData;

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Example Site";
    o.Language = "en";
});

builder.Services.AddBevelSocialCards(o =>
{
    o.SiteName = "Example Site";
});

var app = builder.Build();
app.MapSocialCards<Post>(
    "/cards/{Slug}.png",
    (ISiteData data) => data.Posts,
    post => new SocialCardData
    {
        Title = post.Title,
        Description = post.Description,
    });
```

Wrap your layout in `<StructuredDataScope>`, emit
`<StructuredData />` and `<SocialCardMeta />` inside `<head>`, and
add a typed node such as `ArticleNode` or `ProductNode` on each
content page:

```razor title="Components/MainLayout.razor"
@using Bevel.SocialCards
@using Bevel.StructuredData.Components

<StructuredDataScope>
<!doctype html>
<html lang="en">
<head>
  <SeoHead Title="@Title" Description="@Desc" Url="@Url" />
  <SocialCardMeta Item="@Item" Alt="@Title" />
  <StructuredData />
</head>
<body>@Body</body>
</html>
</StructuredDataScope>
```

At export time, `Bevel.StructuredData` re-reads every JSON-LD block
and fails the build if any markup is invalid.

## Optimize images and minify exported assets

Add <xref:extensions/bevel-images> to emit responsive WebP variants
with intrinsic `width` and `height` attributes, and
<xref:extensions/bevel-minify> to shrink exported HTML, CSS, and
JavaScript.

```bash title="Terminal"
dotnet add package Bevel.Images
dotnet add package Bevel.Minify
```

Enable both packages and turn on <xref:BevelOptions.Fingerprinting>
so static hosts can cache hashed assets for a year:

```csharp title="Program.cs" nocompile
using Bevel.Images;

builder.AddBevel(o =>
{
    o.SiteUrl = "https://example.com";
    o.Fingerprinting = true;
});

builder.Services.AddBevelImages();
builder.Services.AddBevelMinify();

var app = builder.Build();
app.MapMinifiedAssets("Styles");
```

Render content images with `<BevelImage>` so browsers pick the
smallest matching WebP file and reserve layout space before load:

```razor title="Pages/HomePage.razor"
<BevelImage Src="/img/hero.png"
            Alt="Product workspace overview"
            Priority="true" />
```

## Export static host redirects and custom 404 pages

Static hosts serve exported files directly, so permanent 301
redirects and 404 rewrites belong in host config files. Drop the
config under `wwwroot/` so Bevel copies it into `dist/`, or emit it
from a route handler with `BevelResults.Text` or `BevelResults.Json`
when you generate redirects from a dataset.

::: tabs

### Cloudflare Pages

Add a `_redirects` file in `wwwroot/` for 301 redirects. Cloudflare
Pages serves your exported root `404.html` automatically.

```text title="wwwroot/_redirects"
/old-path/  /new-path/  301
/docs/v1/*  /docs/:splat  301
```

== Netlify

Netlify reads the same `_redirects` format from the publish folder
and serves a root `404.html` automatically.

```text title="wwwroot/_redirects"
/old-path/  /new-path/  301
/docs/v1/*  /docs/:splat  301
```

== Azure Static Web Apps

Add `staticwebapp.config.json` in `wwwroot/` to define both 301
redirects and the 404 rewrite to `/404.html`.

```json title="wwwroot/staticwebapp.config.json"
{
  "routes": [
    {
      "route": "/old-path/",
      "redirect": "/new-path/",
      "statusCode": 301
    }
  ],
  "responseOverrides": {
    "404": { "rewrite": "/404.html", "statusCode": 404 }
  }
}
```

== GitHub Pages

Put your custom domain in `wwwroot/CNAME`, map `/404.html`, and keep
`TrailingSlash = BevelTrailingSlash.Always`. GitHub Pages does not
read redirect rule files. For moved pages, add
`<meta name="robots" content="noindex, follow" />` with a link to
the new URL, or redirect at your DNS provider.

```text title="wwwroot/CNAME"
example.com
```

:::

When your redirects come from a dataset, generate the file in code
with `BevelResults.Text`:

```csharp title="Program.cs" nocompile
app.MapStatic("/_redirects", (ISiteData data) =>
{
    var lines = data.Redirects
        .Select(r => $"{r.From}  {r.To}  301");
    return BevelResults.Text(string.Join('\n', lines) + "\n");
});
```

## Verify before you deploy

Run a Release export before publishing so every validator, sitemap,
and asset rule runs under production settings.

::: steps

### Run the Release export

Use `--no-launch-profile` so `launchSettings.json` cannot switch the
environment to `Development`.

```bash title="Terminal"
dotnet run -c Release --no-launch-profile \
  -- --bevel-build dist
```

### Check generated SEO outputs

Open `dist/sitemap.xml` and `dist/robots.txt` to confirm every
URL uses your production `https://` origin and excludes drafts or
utility routes.

### Confirm structured data and social cards

Verify the export finished with zero JSON-LD validation errors from
`Bevel.StructuredData`. Spot-check a generated PNG under
`dist/cards/` to confirm text sits inside the safe area and all
characters render cleanly.

:::

## Related

- <xref:pages/other-files>
- <xref:extensions/bevel-structureddata>
- <xref:extensions/bevel-structureddata/visualizer>
- <xref:extensions/bevel-socialcards>
- <xref:extensions/bevel-socialcards/builder>
- <xref:extensions/bevel-images>
- <xref:extensions/bevel-minify>
- <xref:deploy/other-hosts>
- [Blazor SEO and static HTML with Razor components](/blog/blazor-seo-static-html-razor-components/)
- [Open Graph image size and testing guide](/blog/open-graph-image-size-and-testing-guide/)
