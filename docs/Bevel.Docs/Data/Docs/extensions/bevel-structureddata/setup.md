---
title: Set it up
seoTitle: "Set up Bevel.StructuredData"
description: Install Bevel.StructuredData, register it, set SiteUrl, wire the layout, and look up every option and its default.
order: 2
since: "0.7"
---

Setup is a package, one registration, your site URL and one tag in the layout. The steps below walk through each, then
list every option.

```csharp title="Program.cs"
using Bevel.StructuredData;

builder.AddBevel(options =>
{
    options.SiteUrl = "https://example.com";
});

builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "The Bevel Dispatch";
    o.Language = "en";
});
```

::: steps

### Install the package

```bash title="Terminal"
dotnet add package Bevel.StructuredData
```

### Set SiteUrl

JSON-LD uses absolute `@id` and `url` values, so the package needs `BevelOptions.SiteUrl`.
See [SiteUrl and PathBase](#siteurl-and-pathbase).

### Register the package

You call `AddBevelStructuredData`. Calling it twice keeps one registration and applies each callback in order. Options
are validated at startup, and an invalid value fails with [[BEVEL119]].

### Wire your layout

You wrap the layout once and put exactly one `<StructuredData />` in the `<head>`. See [Layout wiring](#layout-wiring).
:::

Here is how the sample blog registers it:

<<< @/samples/Bevel.SampleBlog/Program.cs#structured-data

<Screenshot Src="/img/bevel-structureddata/scope-flow-light.png" Dark="/img/bevel-structureddata/scope-flow-dark.png" Alt="Three-step diagram showing site defaults, layout nodes, and page items merged by a scoped collector into one validated application/ld+json script tag." Caption="Site, layout, and page nodes merge into one JSON-LD @graph tag per rendered page." />

## SiteUrl and PathBase

Absolute URLs do not depend on where a page is served from. The package builds every `@id` from `BevelOptions.SiteUrl`
plus `PathBase`, so a site hosted at `https://me.github.io/repo/` gets `https://me.github.io/repo/#website`.

| Situation                             | What happens                                                 |
|---------------------------------------|--------------------------------------------------------------|
| `SiteUrl` is set                      | JSON-LD is emitted.                                          |
| `SiteUrl` is missing during an export | The export fails with [[BEVEL118]].                          |
| `SiteUrl` is missing in development   | One warning is logged per process, and no JSON-LD is emitted. |

Relative `@id` URLs change meaning per page, so Bevel fails the export rather than publishing broken references. See <xref:extensions/bevel-structureddata/troubleshooting#bevel118-siteurl-is-not-set>.

## Layout wiring

The scope creates one graph per render and shares it with the `<head>`, the body and any `SectionContent`. A head
component alone cannot see nodes that pages add from the body.

```razor title="Components/MainLayout.razor" nocompile
<StructuredDataScope>
<html lang="en">
<head>
  <meta charset="utf-8"/>
  <title>...</title>
  <StructuredData />
  <SectionOutlet SectionName="head"/>
</head>
<body>
  @Body
</body>
</html>
</StructuredDataScope>
```

The sample blog's `MainLayout.razor` does the same, with its own header and footer around `@Body`.

Place exactly one `<StructuredData />` in the layout. A second one logs a warning and emits a second script. Add
`@using Bevel.StructuredData.Components` to your `_Imports.razor` if the components do not resolve.

### Content Security Policy nonce

If your site sends a Content Security Policy that restricts scripts, pass your nonce. The package HTML-encodes it when
it writes the attribute.

```razor title="Components/MainLayout.razor" nocompile
<StructuredData Nonce="@nonce" />
```

A JSON-LD block is data, not executable JavaScript. A nonce is ordinarily used to allow-list inline scripts or styles
under CSP; add one only if your policy or tooling explicitly requires it.
See [MDN: the nonce attribute](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/nonce).

## Options

Set these in `AddBevelStructuredData`. Every URL must be an absolute `http(s)` URL or a site-relative path that starts
with a single `/`.

| Option                        | Type                                       | Default     | What it does                                                                                                                       |
|-------------------------------|--------------------------------------------|-------------|------------------------------------------------------------------------------------------------------------------------------------|
| `SiteName`                    | `string?`                                  | `null`      | The WebSite node's `name`. With `null`, no WebSite node is written.                                                                |
| `SiteAlternateName`           | `string?`                                  | `null`      | The WebSite `alternateName`, such as a short brand name.                                                                           |
| `SiteDescription`             | `string?`                                  | `null`      | The WebSite `description`.                                                                                                         |
| `SiteUrl`                     | `string?`                                  | `null`      | The WebSite `url`. With `null`, it is the site root (`SiteUrl` plus `PathBase`).                                                   |
| `OrganizationName`            | `string?`                                  | `null`      | The publisher Organization's `name`. With `null`, no Organization node is written.                                                 |
| `OrganizationUrl`             | `string?`                                  | `null`      | The Organization `url`. With `null`, it is the site root.                                                                          |
| `OrganizationLogo`            | `string?`                                  | `null`      | The Organization `logo` image URL.                                                                                                 |
| `OrganizationSameAs`          | `IList<string>`                            | empty       | Profile URLs, such as social accounts.                                                                                             |
| `IncludeSiteNodesOnEveryPage` | `bool`                                     | `true`      | Write the WebSite and Organization nodes on every page.                                                                            |
| `ValidateExport`              | `bool`                                     | `true`      | Validate every JSON-LD block after export.                                                                                         |
| `ImageResolver`               | `Func<IServiceProvider, object, string?>?` | `null`      | Finds an image URL for a page item. See [the SocialCards hook](xref:extensions/bevel-structureddata/usage#image-from-socialcards). |
| `Language`                    | `string?`                                  | `null`      | A BCP 47 tag such as `en` or `en-US`, written as `inLanguage`.                                                                     |
| `Diagnostics`                 | `StructuredDataDiagnostics`                | `Summary`   | `Summary` logs one line per export. `Detailed` logs every advisory issue.                                                          |
| `ReportDirectory`             | `string`                                   | `obj/bevel` | Where the report files go, relative to the content root. It must stay inside the content root.                                     |

`SiteUrl` here is separate from `BevelOptions.SiteUrl`. Set the Bevel one so ids can be absolute. Set this one only if
the WebSite `url` should differ.

> [!TIP]
> Google reads site names from a WebSite node with a `name` and the canonical home page `url`, on the domain or
> subdomain root. A project site served under a subdirectory such as `/repo/` cannot have a distinct Google site name.
> See [site names](https://developers.google.com/search/docs/appearance/site-names).

## Further reading

- [Site names](https://developers.google.com/search/docs/appearance/site-names), Google
- [Organization](https://developers.google.com/search/docs/appearance/structured-data/organization), Google
- [schema.org/WebSite](https://schema.org/WebSite) and [schema.org/Organization](https://schema.org/Organization)
- [MDN: `<script>`](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/script)

## Related

- <xref:extensions/bevel-structureddata>
- <xref:extensions/bevel-structureddata/usage>
- <xref:extensions/bevel-structureddata/visualizer>
- <xref:extensions/bevel-structureddata/troubleshooting>
