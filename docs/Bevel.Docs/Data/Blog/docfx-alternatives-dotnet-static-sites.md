---
title: DocFX alternatives and C# static site generators in 2027
description: Compare DocFX, Statiq, Blazor Static SSR, and Bevel to pick the best C# static site generator for .NET documentation, blogs, and product sites.
seoTitle: "DocFX Alternatives & C# Static Site Generators | Bevel"
date: 2026-12-22
tags:
  - DocFX
  - Comparison
  - ASP.NET Core
  - Razor
---

If you search for a C# static site generator or .NET documentation generator, [DocFX](https://dotnet.github.io/docfx/) is almost always the first name you see. It has served the .NET ecosystem for years (especially for generating API reference pages from [XML documentation comments](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/xmldoc/)), but teams building custom docs, developer portals, blogs, or marketing sites run into its limits quickly.

## Where DocFX shines (and where it hurts)

DocFX was built as a C# documentation generator that turns `.csproj` metadata and Markdown into Microsoft Learn-style API documentation. If your main goal is auto-generating namespace and class reference pages from C# XML documentation comments with minimal design changes, DocFX still works fine.

Teams start looking for DocFX alternatives when they need more than a default API reference shell:

- **Templating friction.** Customizing DocFX layouts means working with [Mustache](https://mustache.github.io/) templates, `docfx.json` configuration, and a separate frontend asset pipeline instead of the [Razor](https://learn.microsoft.com/en-us/aspnet/core/mvc/views/razor) components your team writes every day.
- **Rigid content models.** DocFX expects documentation trees. Modeling structured datasets (release changelogs, conference schedules, product catalogs, author profiles) feels bolted on.
- **Missing modern web pieces.** Build-time responsive WebP images, generated [Open Graph](https://ogp.me/) social cards, [schema.org JSON-LD](https://schema.org/), and static full-text search all require custom glue scripts.

<Screenshot Src="/img/blog/docfx-vs-bevel-workflow-light.png" Dark="/img/blog/docfx-vs-bevel-workflow-dark.png" Alt="Capability matrix comparing DocFX, Statiq, Blazor SSR, and Bevel across Razor UI, Typed Data, Static HTML export, built-in WebP and Open Graph images, and XML API Docs." Caption="Comparing .NET static site options across Razor UI, typed data, static HTML export, and built-in web features." />

## C# static site generators compared

If you want to stay in .NET instead of switching to [Hugo](https://gohugo.io/), [Eleventy](https://www.11ty.dev/), or [Astro](https://astro.build/), you have four main options.

| Option | Templating | Content model | Best fit | Trade-offs |
| --- | --- | --- | --- | --- |
| **[DocFX](https://dotnet.github.io/docfx/)** | Mustache / [Liquid](https://shopify.github.io/liquid/) | Markdown + .NET XML API metadata | Auto-generated C# API reference docs | Hard to customize design; non-Razor templates |
| **[Statiq](https://www.statiq.dev/)** | Razor / Markdown | Dynamic `IDocument` key-value pipelines | General static sites with custom pipelines | Untyped document bags; heavier pipeline boilerplate |
| **[Blazor Static SSR](https://learn.microsoft.com/en-us/aspnet/core/blazor/components/render-modes#static-server-side-rendering-static-ssr)** | Razor components | Live ASP.NET Core runtime | Dynamic apps with server-rendered HTML | Still requires a running server; not a static export tool |
| **[Bevel](xref:get-started/quickstart)** | ASP.NET Core Razor | Strongly typed C# `ISiteData` at build time | Docs, blogs, marketing sites, catalogs | Purpose-built for static export (.NET 10+) |

## Razor Pages vs. Blazor Static SSR for static sites

.NET developers often ask whether Blazor Static SSR or [Razor Pages](https://learn.microsoft.com/en-us/aspnet/core/razor-pages/) can double as a static site generator out of the box.

Both render clean HTML on the server without shipping a [WebAssembly](https://webassembly.org/) runtime to the browser. Neither exports a folder of static `.html` files, generates a `sitemap.xml`, pre-renders Open Graph PNG cards, or compiles your Markdown and YAML folders into typed C# collections. You still have to host an ASP.NET Core process somewhere.

Bevel adds the static export layer on top of ASP.NET Core. You write standard Razor components, the same syntax you use in Blazor Static SSR, and map routes with [Minimal APIs](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/overview). During development ([`dotnet watch`](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-watch)), ASP.NET Core serves pages live. At publish time (`--bevel-build`), Bevel crawls every mapped route and writes plain static HTML to disk.

## Markdown to HTML in C# with typed data

Many teams start by rolling their own generator with [Markdig](https://github.com/xoofx/markdig) to convert Markdown to HTML in C#. That works for five pages, until you need front matter validation, syntax highlighting, cross-reference links, table-of-contents extraction, responsive images, and RSS feeds.

With Bevel, you declare a C# record and point it at a folder. Bevel's build-time source generator reads your Markdown, JSON, YAML, CSV, or TOML files during `dotnet build` and exposes them on `ISiteData`:

```csharp title="Data/Guide.cs" nocompile
[DataSource("Guides", "Data/Guides/**/*.md")]
public sealed record Guide(
    string Title,
    string Description,
    int Order,
    string Slug,
    string RawMarkdown);
```

Then you render each guide with a Razor component and map the route in `Program.cs`:

```csharp title="Program.cs" nocompile
builder.AddBevel();
builder.Services.AddBevelMarkdown();
builder.Services.AddBevelPagefind();

var app = builder.Build();
app.MapStatic<GuidePage>("/guides/{Slug}", (ISiteData data) => data.Guides);
app.MapSitemap();
```

Because `ISiteData` is generated at compile time, typos in property names are C# compiler errors, not runtime null-reference exceptions in production.

## Modular packages when you need them

Instead of forcing one monolithic theme or asking you to bolt on npm scripts, Bevel ships optional .NET NuGet packages that plug into your ASP.NET Core host:

- [Bevel.Markdown](xref:extensions/bevel-markdown): Markdig rendering with syntax highlighting, callouts, custom Razor components inside Markdown, and heading outlines.
- [Bevel.Pagefind](xref:extensions/bevel-pagefind): Static full-text search indexed at export time with no backend.
- [Bevel.Images](xref:extensions/bevel-images): Build-time responsive WebP variants with automatic `<picture>` markup.
- [Bevel.SocialCards](xref:extensions/bevel-socialcards): Headless Open Graph PNG cards authored as Razor components. Try the [Open Graph image generator](xref:extensions/bevel-socialcards/builder) in your browser.
- [Bevel.StructuredData](xref:extensions/bevel-structureddata): Typed schema.org JSON-LD (`WebSite`, `Article`, `BlogPosting`, `BreadcrumbList`). Inspect and validate graphs in the [JSON-LD visualizer](xref:extensions/bevel-structureddata/visualizer).
- [Bevel.Feeds](xref:extensions/bevel-feeds): Static RSS, Atom, and JSON feeds.

This site (`getbevel.dev`) runs on those exact packages.

## Moving from DocFX to Bevel

Most DocFX examples start with a `docfx.json` file that wires together metadata folders, content globs, and a Mustache template:

```json title="docfx.json"
{
  "build": {
    "content": [
      { "files": ["articles/**.md", "articles/**/toc.yml"] }
    ],
    "template": ["default", "modern"],
    "dest": "_site"
  }
}
```

With Bevel, you replace `docfx.json` and `toc.yml` with typed C# records and Razor components. You keep your existing Markdown files intact.

::: steps
### Keep your Markdown files
Move your conceptual `.md` articles into `Data/Docs/` and add standard YAML front matter (`title`, `description`, `order`).

### Replace Mustache templates with Razor
Build your layout, header, sidebar, and article shell as normal `.razor` components with plain CSS.

### Export and ship anywhere
Run `dotnet run -c Release -- --bevel-build` in [GitHub Actions](https://docs.github.com/en/actions) and deploy the static output to [GitHub Pages](https://pages.github.com/), [Azure Static Web Apps](/blog/azure-static-web-apps-pricing-dotnet/), [Cloudflare Pages](https://pages.cloudflare.com/), or [Netlify](https://www.netlify.com/).
:::

Follow the [Bevel quickstart](xref:get-started/quickstart), read the [documentation site recipe](xref:recipes/docs-site), learn how to [generate API reference pages from XML docs](xref:recipes/xml-api-docs) or [generate static REST API docs from OpenAPI](xref:recipes/openapi-docs), or see [Static vs. dynamic websites for .NET teams](/blog/static-vs-dynamic-website-dotnet/) for when static-first hosting makes sense across your stack.

Planning a DocFX migration or a custom .NET docs portal? See [Bevel services](/services/) or start a thread in [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions).
