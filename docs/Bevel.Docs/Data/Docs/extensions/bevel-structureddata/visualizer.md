---
title: JSON-LD visualizer and validator
seoTitle: "Free JSON-LD @graph Visualizer & Validator | Bevel"
description: Visualize schema.org JSON-LD @graph links, check Google properties and script safety in your browser, and export Bevel.StructuredData C#.
order: 6
layout: tool
label: Tool
labelTone: neutral
---

Paste raw JSON-LD or a full HTML page to see how every `@id` link
connects in a `@graph` diagram. The tool checks script safety and
Google rich-result properties in your browser with no sign-up and no
uploads, then exports safe JSON-LD or typed C# for
`Bevel.StructuredData`.

<JsonLdVisualizer />

## What the visualizer checks

Every edit re-runs the same table-driven rules that ship inside
`Bevel.StructuredData`, pulled from the package source at build time
so the browser checks stay in sync with the library.

- **Entity links and orphans.** `@id` references draw solid arrows,
  inline typed objects draw dashed arrows, and missing targets render
  as dashed red nodes. Disconnected top-level nodes are flagged as
  orphans when a graph has two or more entities.
- **Script safety.** Raw `<` and `</script>` sequences trigger
  [[BEVEL123]], matching the escaping guard that keeps text values
  from breaking out of `<script type="application/ld+json">` tags.
- **Conflicting `@id` values.** Defining the same `@id` twice with
  different properties triggers [[BEVEL122]] and highlights the node.
- **Multiple script blocks.** When pasted HTML contains two or more
  JSON-LD script elements, click **Merge into `@graph`** to combine
  them into one block.
- **Google properties.** Missing required properties report
  [[BEVEL120]] errors and missing recommended properties report
  [[BEVEL121]] advice, with links to Google Search Central. Turn on
  **Merchant checks** for `Product` nodes to validate merchant
  listing fields too.

## Check JSON-LD automatically in ASP.NET Core

Pasting markup into a browser catches bugs one page at a time. With
`Bevel.StructuredData`, your ASP.NET Core app generates one escaped
`@graph` per page from typed C# records and fails the static export
whenever a page ships invalid JSON-LD.

::: steps
### Install the package

Add the package to your ASP.NET Core project.

```bash title="Terminal"
dotnet add package Bevel.StructuredData
```

### Register your site graph and paste the generated nodes

Switch to the **Bevel C#** tab in the tool above, then copy the
`Program.cs` registration and `<StructuredDataNode>` markup into your
app.

```csharp title="Program.cs" nocompile
using Bevel.StructuredData;

builder.AddBevel(o => o.SiteUrl = "https://example.com");

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Bevel Dispatch";
    o.OrganizationName = "Bevel Studio";
    o.OrganizationLogo = "/img/logo-512.png";
    o.Language = "en";
});
```

### Export and validate every page

Run a Release export to re-read every generated HTML file on disk and
write a structured data report to `obj/bevel/`.

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```
:::

## Common questions

These answers cover how the graph model, script escaping, and privacy
controls work on this page.

### How does `@graph` link entities together?

Give an entity an `@id` URL (such as `https://example.com/#org`),
then point to it from another node using `{ "@id": "..." }`. The
visualizer draws a solid arrow for each resolved link so you can spot
typos and broken references right away.

### Why merge multiple JSON-LD script blocks?

Pages often emit separate `<script type="application/ld+json">` tags
from different layouts, plugins, or templates. Merging them into one
`@graph` gives crawlers one connected entity map and makes duplicate
`@id` conflicts easy to catch before publishing.

### Why does a raw `<` character fail validation?

Inside an HTML `<script>` element, a literal `</script>` inside a
JSON string closes the tag early and exposes your page to broken
markup or script injection. Replacing `<` with `\u003C` keeps the
JSON identical for parsers while staying safe inside HTML.

### Is my pasted HTML or JSON uploaded anywhere?

No. Parsing, graph layout, validation, SVG download, and share-link
compression all run locally in your browser. Share links store your
compressed input in the URL `#hash` fragment, which browsers do not
send to the server.

## Related

- <xref:extensions/bevel-structureddata>
- <xref:extensions/bevel-structureddata/setup>
- <xref:extensions/bevel-structureddata/usage>
- <xref:extensions/bevel-structureddata/validation>
- <xref:extensions/bevel-structureddata/troubleshooting>
