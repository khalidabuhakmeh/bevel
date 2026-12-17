---
title: Bevel.StructuredData
description: Add safe schema.org JSON-LD to your pages with the optional Bevel.StructuredData package, typed nodes and an export check that fails on invalid markup.
order: 5
since: "0.7"
---

Search engines read JSON-LD to show rich results for your pages. Bevel.StructuredData writes it from typed nodes and
fails the export when the markup is invalid.

```bash title="Terminal"
dotnet add package Bevel.StructuredData
```

```csharp title="Program.cs" nocompile
using Bevel.StructuredData;

builder.AddBevel(options =>
    options.SiteUrl = "https://example.com");

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "My blog";
    o.Language = "en";
});
```

```razor title="Components/MainLayout.razor" nocompile
<StructuredDataScope>
<html lang="en">
<head>
  <StructuredData />
</head>
<body>@Body</body>
</html>
</StructuredDataScope>
```

```razor title="Pages/PostPage.razor" nocompile
<StructuredDataNode Node="@(new ArticleNode
  {
    Type = ArticleType.BlogPosting,
    Headline = Post.Title,
    DatePublished = Post.Date,
  })" />
```

Structured data is a block of JSON in your page that tells machines what the page is about: an article, an event, a
product. `Bevel.StructuredData` writes that block for you. It is the schema.org vocabulary, written
as [JSON-LD](https://www.w3.org/TR/json-ld11/) in a `<script type="application/ld+json">` element.

You describe your content with typed C# records. The package serializes them with the escaping that keeps a `</script>`
in your text from breaking the page, merges them into one `@graph` per page, and links them with stable `@id` values. At
export, it re-reads every page it wrote and fails the build on invalid JSON-LD.

## Should you use it?

Use `Bevel.StructuredData` when your pages describe real, visible entities that search engines can display as rich
results — such as articles with authors, events with physical locations and dates, or products with prices and
availability.

Keep expectations realistic: structured data is not a generic ranking factor, never guarantees a rich result, and does
not replace Open Graph link previews (see <xref:extensions/bevel-socialcards>). Skip it when nobody consumes the schema
type or when keeping the facts in sync is not worth the effort.

> [!NOTE]
> **Preview.** The package is new, and its API may change before 1.0. You can also write JSON-LD by hand without this
> package.

## Quick start

Five steps to add JSON-LD to your site: install, configure, wrap your layout, describe a page, export.

::: steps

### Install the package

You run `dotnet add package Bevel.StructuredData` in your site project.

### Set the site URL and register the package

JSON-LD needs absolute URLs, so you set `BevelOptions.SiteUrl`. Then you call `AddBevelStructuredData`. Without a
`SiteUrl`, an export fails with [[BEVEL118]]. See [Set it up](xref:extensions/bevel-structureddata/setup).

### Wrap your layout

You wrap the layout in `<StructuredDataScope>` and put one `<StructuredData />` in the `<head>`. The scope hands one
graph to everything inside the layout.

### Add a node on a page

You add `<StructuredDataNode Node="..."/>` to a page. Site nodes (WebSite, Organization) come from your options.
See [Use it](xref:extensions/bevel-structureddata/usage).

### Export

You run your normal export. Bevel validates every JSON-LD block it wrote. Paste a page into
the [Rich Results Test](https://search.google.com/test/rich-results) to see what Google reads.
See [Check it](xref:extensions/bevel-structureddata/validation).
:::

::: cards

- [Set it up](/extensions/bevel-structureddata/setup/){icon=build} — Install, register, every option, SiteUrl and the
  CSP nonce.
- [Use it](/extensions/bevel-structureddata/usage/){icon=article} — JsonLd, the graph model, dates, and one section per
  type.
- [Commerce](/extensions/bevel-structureddata/commerce/){icon=sell} — Products, offers, brands, reviews and ratings, and
  the policies behind them.
- [Check it](/extensions/bevel-structureddata/validation/){icon=rule} — The export validator, the report files and
  external testing tools.
- [Troubleshooting](/extensions/bevel-structureddata/troubleshooting/){icon=bug_report} — [[BEVEL118]] to [[BEVEL124]],
  and the usual surprises.
  :::

## Further reading

- [Introduction to structured data](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data),
  Google Search Central
- [Schema.org](https://schema.org/docs/about.html), about the vocabulary
- [JSON-LD 1.1](https://www.w3.org/TR/json-ld11/), W3C Recommendation

## Related

- <xref:extensions/bevel-socialcards>
