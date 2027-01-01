---
title: Why Blazor SEO struggles and how static Razor fixes it
description: Compare Blazor WebAssembly, Blazor Server, Blazor Static SSR, Razor Pages, and Bevel to fix .NET SEO, cut bundle size, and export plain HTML.
seoTitle: "Blazor SEO vs. Static Razor in ASP.NET Core | Bevel"
date: 2026-12-22
tags:
  - Blazor
  - SEO
  - Razor
  - ASP.NET Core
---

If you build a public marketing site, docs portal, or product catalog with [Blazor](https://dotnet.microsoft.com/en-us/apps/aspnet/web-apps/blazor), search indexing is the first wall you hit. Search engines and social link previews expect finished HTML on the first byte, not a loading spinner waiting on a .NET runtime or a SignalR circuit.

I have watched fantastic sites and long-standing .NET community pillars disappear from search results after making this exact mistake. Don't let it happen to yours. You can keep writing Razor components and still ship fast, crawlable HTML by moving rendering from request time to build time.

## Where each Blazor hosting model hurts public sites

Blazor gives you three hosting models, and each behaves differently when Googlebot or a Slack link unfurler hits your URL.

- **Blazor WebAssembly (WASM).** The browser downloads the .NET runtime and assemblies before rendering anything meaningful. Slack, X, LinkedIn, and Discord unfurlers skip WebAssembly completely, and search crawlers burn crawl budget on empty shells unless you maintain prerendering scripts or a third-party rendering proxy.
- **Blazor Server.** The first HTML response arrives quickly, then every visitor opens a stateful SignalR circuit on your server. A post hitting the front page of Hacker News or ranking on Google turns directly into memory and compute pressure.
- **Blazor Static SSR.** Static SSR renders Razor components to plain HTML on the server with no WebAssembly bundle and no SignalR circuit. It solves crawlability, though you still run and patch a live ASP.NET Core server for pages that might change once a week.

Interactive Blazor fits internal dashboards and authenticated apps. Public content sites have a different job: answer a search query fast and get out of the way.

## Razor Pages vs. Blazor vs. static Razor export

When a .NET team weighs Razor Pages, Blazor render modes, and Bevel for a public site, the trade-off comes down to where HTML is rendered and what you have to host.

| Approach | First-byte HTML | Client JS / WASM | Live server required | Best fit |
| --- | --- | --- | --- | --- |
| **Blazor WebAssembly** | Loading shell unless prerendered | Multi-MB `.wasm` + runtime | No (static files) | Interactive client apps behind login |
| **Blazor Server** | Server-rendered + SignalR circuit | SignalR script | Yes (sticky sessions) | Real-time internal apps |
| **Blazor Static SSR** | Clean HTML per request | None by default | Yes (ASP.NET Core host) | Dynamic public pages with per-request data |
| **Razor Pages** | Clean HTML per request | None by default | Yes (ASP.NET Core host) | Traditional server-rendered web apps |
| **[Bevel](xref:get-started/quickstart)** | Pre-built `.html` on a CDN | None unless you add it | No (static export) | Docs, blogs, marketing sites, catalogs |

Bevel keeps `.razor` components, C# records, dependency injection, and `dotnet watch`, while dropping the WebAssembly runtime, SignalR circuits, and a 24/7 app server for static content.

## Build-time Razor HTML with Bevel

In Bevel, your content lives in Markdown, JSON, YAML, or XML files under `Data/`. During `dotnet build`, Bevel checks every file and generates a strongly typed `ISiteData` interface.

```csharp title="Data/Product.cs" nocompile
[DataSource("Products", "Data/Products/*.md")]
public sealed record Product(
    [Unique] string Slug,
    string Name,
    string Description,
    decimal PriceUsd,
    string RawMarkdown);
```

Your page is a normal Razor component. You write semantic HTML, `<title>`, meta tags, and [Bevel.StructuredData](xref:extensions/bevel-structureddata) JSON-LD nodes with full C# IntelliSense:

```razor title="Pages/ProductPage.razor"
@using Bevel.StructuredData

<StructuredDataNode Node="@(new ProductNode
{
    Name = Item.Name,
    Description = Item.Description,
    Offers = new OfferNode { Price = Item.PriceUsd, PriceCurrency = "USD" },
})" />

<article>
    <h1>@Item.Name</h1>
    <p>@Item.Description</p>
</article>

@code {
    [Parameter, EditorRequired]
    public Product Item { get; set; } = default!;
}
```

In `Program.cs`, you map one static route per item and generate `sitemap.xml`:

```csharp title="Program.cs" nocompile
using Bevel;
using Bevel.StructuredData;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel(o => o.SiteUrl = "https://example.com");
builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Northwind Tools";
    o.Language = "en";
});

var app = builder.Build();
app.MapStatic<ProductPage>("/products/{Slug}", (ISiteData data) => data.Products);
app.MapSitemap();
app.Run();
```

Exporting renders every route once and writes plain HTML to disk:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build ./dist
```

Every crawler, browser, and social preview bot gets finished HTML, canonical tags, generated Open Graph cards ([Bevel.SocialCards](xref:extensions/bevel-socialcards) and the browser [Open Graph image generator](xref:extensions/bevel-socialcards/builder)), and validated schema.org JSON-LD ([Bevel.StructuredData](xref:extensions/bevel-structureddata) and the browser [JSON-LD visualizer](xref:extensions/bevel-structureddata/visualizer)) straight from a CDN.

## Keep interactivity where it belongs

Public pages and interactive apps work best when you split them cleanly.

::: steps
### Export your public content pages
Put your marketing pages, documentation, blog posts, and product catalog into Bevel so a CDN serves them with zero server latency.

### Add client-side search without a backend
Install [Bevel.Pagefind](xref:extensions/bevel-pagefind) to index your exported HTML at build time and serve low-bandwidth search from static files.

### Run dynamic APIs or Blazor behind `/app`
Host your checkout, customer portal, or authenticated Blazor app under `/app` or `app.example.com`, or serve live Minimal API endpoints beside static Bevel pages in the same ASP.NET Core project.
:::

## Next steps

- Create a site in five minutes with the [Bevel quickstart](xref:get-started/quickstart).
- Add validated schema.org JSON-LD with [Bevel.StructuredData](xref:extensions/bevel-structureddata), or inspect `@graph` links in the [JSON-LD visualizer](xref:extensions/bevel-structureddata/visualizer).
- Follow [Technical SEO for Bevel sites](xref:recipes/seo) for canonicals, sitemaps, `robots.txt`, and static host redirects.
- Read [Open Graph image size, meta tags, and testing guide](/blog/open-graph-image-size-and-testing-guide/) for 1200×630 card specs and testing.
- Comparing .NET static site tools? Read [DocFX alternatives and C# static site generators in 2027](/blog/docfx-alternatives-dotnet-static-sites/).
- Moving a Blazor marketing or docs site to static-first ASP.NET Core? See [Bevel services](/services/) or open a thread in [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions).
