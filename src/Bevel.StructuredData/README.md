# Bevel.StructuredData

> **Preview (pre-1.0):** optional schema.org JSON-LD structured data for [Bevel](https://khalidabuhakmeh.github.io/bevel/) sites. It writes XSS-safe `<script type="application/ld+json">` output, one merged `@graph` per page with stable absolute `@id` values, typed nodes, Google guidance checks and an export validator.

Structured data by itself is not a generic ranking factor. It can make a page eligible for rich results, and Google decides whether one appears. See [Why use it](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-structureddata/why/).

## Quick start

```bash
dotnet add package Bevel.StructuredData
```

JSON-LD needs absolute URLs, so set `BevelOptions.SiteUrl` and register the package:

```csharp
builder.AddBevel(o => o.SiteUrl = "https://example.com");
builder.Services.AddBevelStructuredData(o => o.SiteName = "My site");
```

In your layout, wrap the body in a scope and put `<StructuredData />` in the head:

```razor
<StructuredDataScope>
    <head>
        <StructuredData />
    </head>
    <body>@Body</body>
</StructuredDataScope>
```

On a page, add a node:

```razor
<StructuredDataNode Node="@(new ArticleNode { Headline = Post.Title })" />
```

Export as usual (`dotnet run -c Release -- --bevel-build`). The export validator scans every page, and a summary of Google-recommended properties you have not set is written under `obj/bevel`.

Docs: [Bevel.StructuredData](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-structureddata/), [why](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-structureddata/why/), [set it up](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-structureddata/setup/), [use it](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-structureddata/usage/), [commerce](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-structureddata/commerce/), [check it](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-structureddata/validation/) and [troubleshooting](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-structureddata/troubleshooting/).

## Preview notes

The API may change before 1.0. Bevel reports what Google *recommends* and never invents a value. Google's guidance was last checked on 2026-12-03.
