---
title: Why Blazor SEO struggles and how static Razor fixes it
description: Compare Blazor WebAssembly, Blazor Server, Blazor Static SSR, Razor Pages, and Bevel to fix .NET SEO, cut bundle size, and export plain HTML.
seoTitle: Blazor SEO vs. Static Razor Sites in ASP.NET Core — Bevel
date: 2026-12-22
tags:
  - Blazor
  - SEO
  - Razor
  - ASP.NET Core
---

If you build a public marketing site, docs portal, or product catalog with [Blazor](https://dotnet.microsoft.com/en-us/apps/aspnet/web-apps/blazor), search indexing is usually the first wall you hit. Search engines and social unfurlers expect finished HTML on the first byte, not a loading spinner waiting for a .NET runtime or a SignalR circuit.

You do not need to abandon Razor components to get clean HTML and fast Core Web Vitals. You just need to move rendering from request time to build time.

## Why Blazor SEO breaks down on public sites

Blazor ships three main hosting models, and each carries a different trade-off for search crawlers and link previews.

- **Blazor WebAssembly (WASM).** The browser downloads the .NET runtime and assemblies before rendering your page. Link unfurlers (Slack, X, LinkedIn, Discord) do not execute WebAssembly, and search crawlers burn crawl budget waiting on client rendering unless you bolt on prerendering scripts or a third-party proxy.
- **Blazor Server.** Initial HTML arrives faster, but every visitor opens a stateful SignalR circuit on your server. Traffic spikes from a launch or a search-result surge scale your memory and compute bill directly.
- **Blazor Static SSR.** Introduced in .NET 8, Static SSR renders Razor components to plain HTML on the server with no WebAssembly bundle and no SignalR circuit. You still have to host and patch a live ASP.NET Core process for pages that rarely change.

For internal dashboards and line-of-business apps, interactive Blazor makes sense. For public content pages that need search traffic, runtime rendering is unnecessary overhead.

## Razor Pages vs. Blazor vs. static Razor export

When .NET teams compare Razor Pages, Blazor render modes, and Bevel for a public site, the decision comes down to where HTML is rendered and what runs in production.

| Approach | First-byte HTML | Client JS / WASM | Live server required | Best fit |
| --- | --- | --- | --- | --- |
| **Blazor WebAssembly** | Loading shell unless prerendered | Multi-MB `.wasm` + runtime | No (static files) | Interactive client apps behind login |
| **Blazor Server** | Server-rendered + SignalR circuit | SignalR script | Yes (sticky sessions) | Real-time internal apps |
| **Blazor Static SSR** | Clean HTML per request | None by default | Yes (ASP.NET Core host) | Dynamic public pages with per-request data |
| **Razor Pages** | Clean HTML per request | None by default | Yes (ASP.NET Core host) | Traditional server-rendered web apps |
| **[Bevel](xref:get-started/quickstart)** | Pre-built `.html` on a CDN | None unless you add it | No (static export) | Docs, blogs, marketing sites, catalogs |

Notice what Bevel keeps: standard `.razor` components, C# records, dependency injection, and `dotnet watch`. Notice what it drops: the WebAssembly runtime, SignalR circuits, and a 24/7 application server for static content.

## Build-time Razor HTML with Bevel

With Bevel, your content lives in Markdown, JSON, YAML, or XML files under `Data/`. During `dotnet build`, Bevel validates every file and generates a typed `ISiteData` interface.

```csharp title="Data/Product.cs" nocompile
[DataSource("Products", "Data/Products/*.md")]
public sealed record Product(
    [Unique] string Slug,
    string Name,
    string Description,
    decimal PriceUsd,
    string RawMarkdown);
```

Your page is a standard Razor component. You write semantic HTML, `<title>`, meta tags, and [Bevel.StructuredData](xref:extensions/bevel-structureddata) JSON-LD nodes with full C# IntelliSense:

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

In `Program.cs`, you map one static route per item and add a sitemap:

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

When you export, Bevel renders every route once and writes plain HTML to disk:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build ./dist
```

Every crawler, browser, and social preview bot receives complete HTML, canonical tags, Open Graph cards ([Bevel.SocialCards](xref:extensions/bevel-socialcards)), and validated schema.org JSON-LD directly from a CDN edge node.

## Keep interactivity where you actually need it

Going static-first does not lock you out of dynamic features.

::: steps
### Export your public content pages
Put your marketing pages, documentation, blog posts, and product catalog into Bevel so they load from a CDN with zero server latency.

### Add client-side search without a backend
Install [Bevel.Pagefind](xref:extensions/bevel-pagefind) to index your exported HTML at build time and serve low-bandwidth search directly from static files.

### Keep dynamic APIs or Blazor apps separate
Host your checkout, customer portal, or authenticated Blazor app under `/app` or a subdomain (`app.example.com`), or run live Minimal API endpoints beside static Bevel pages in the same ASP.NET Core project.
:::

## Next steps

If you already know Razor, you can ship a crawlable, zero-runtime static site in five minutes without adopting a JavaScript toolchain.

- Create your first site with the [Bevel quickstart](xref:get-started/quickstart).
- Add validated schema.org JSON-LD with [Bevel.StructuredData](xref:extensions/bevel-structureddata).
- Comparing .NET static site tools? Read [DocFX alternatives and C# static site generators in 2027](/blog/docfx-alternatives-dotnet-static-sites/).
- Migrating a slow Blazor marketing or documentation site to static-first ASP.NET Core? Start a thread in [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions) or reach out to [Khalid Abuhakmeh](https://khalidabuhakmeh.com).
