---
title: Troubleshooting
seoTitle: "Bevel.StructuredData troubleshooting"
description: Fix BEVEL118 to BEVEL124 from Bevel.StructuredData, and the usual surprises, such as no JSON-LD in development, two scripts or a CSP that blocks the script.
order: 6
since: "0.7"
---

Start with an export to trigger full JSON-LD validation and inspect every `BEVEL1xx` diagnostic:

> [!TIP]
> Paste broken HTML or JSON-LD into the [JSON-LD visualizer](/extensions/bevel-structureddata/visualizer/#v=1&p=broken-example) to see [[BEVEL120]] to [[BEVEL123]] findings and missing `@id` links right in your browser.

```bash title="Terminal"
dotnet run -c Release -- --bevel-build \
  --bevel-out obj/bevel/site-preview
```

Every Bevel.StructuredData message has a `BEVEL1xx` code and a help link:

| Code         | Severity                              | Meaning                                        |
|--------------|---------------------------------------|------------------------------------------------|
| [[BEVEL118]] | Error (export), warning (development) | `SiteUrl` is not set.                          |
| [[BEVEL119]] | Error                                 | A URL or option value is not valid.            |
| [[BEVEL120]] | Error, or warning                     | A node is malformed or misplaced.              |
| [[BEVEL121]] | Warning                               | A Google-recommended property is missing.      |
| [[BEVEL122]] | Error                                 | One `@id` has two different nodes.             |
| [[BEVEL123]] | Error                                 | Invalid or unsafe JSON-LD in an exported page. |
| [[BEVEL124]] | Warning                               | More than one Event on a page.                 |

## BEVEL118: SiteUrl is not set

The package builds absolute `@id` and `url` values, and it needs `BevelOptions.SiteUrl` for that. In an export, this is
an error. In development, it logs one warning per process and emits nothing.

Fix: set the Bevel site URL, not only the package option.

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.SiteUrl = "https://example.com";
});
```

If you host under a sub-path, add `PathBase` too.
See [SiteUrl and PathBase](xref:extensions/bevel-structureddata/setup#siteurl-and-pathbase).

## BEVEL119: invalid URL or option

An option, a node URL, or an `@id` is not an absolute `http(s)` URL or a site-relative path starting with one `/`.
Backslashes, spaces, control characters, and `//` at the start are rejected. `Language` must be a BCP 47 tag such as
`en-US`. `ReportDirectory` must be a relative path inside the content root.

Fix: use `https://example.com/page/` or `/page/`. The message names the option.

## BEVEL120: malformed node

A node cannot produce valid output.

**Errors (fail the export):**
- A breadcrumb with fewer than two items, or an `Event` missing `startDate` or `location`.
- A `priceCurrency` that is not three uppercase letters, or a `Gtin` not 8, 12, 13, or 14 digits.
- A `ProfilePage` missing `mainEntity` name, a `MerchantListing` breaking merchant rules, or an `ImageResolver` that throws.

**Warnings (property or directive ignored):**
- A `<StructuredDataNode>` rendered without `<StructuredDataScope>` around the layout.
- An `@id` or `@type` key inside `Extra`.

Fix: follow the node, property, and guide link in the message. Under `dotnet watch`, the page still renders what it can.

## BEVEL121: recommended property missing

A warning. Google *recommends* a property you did not set, such as an article's `image` or `dateModified`. Your page
still exports, and Bevel never makes up a value.

Fix: add the property if you have the data, or ignore the advice. The full list is in
`obj/bevel/structured-data-report.md`. See [Check it](xref:extensions/bevel-structureddata/validation#report-files). Set
`Diagnostics = Detailed` to see each one in the log.

## BEVEL122: duplicate @id

Two different nodes share one `@id` on a page, so a consumer cannot tell which is true. Bevel keeps the first. Identical
duplicates and bare references are fine.

Fix: give each node its own id. Do not reuse `StructuredDataIds.Article` for two articles on one page. If the same author appears on every post, reuse `StructuredDataIds.Person(links, "ada")` so identical nodes collapse into one, or point to an existing node with `new NodeRef(id)`.

## BEVEL123: invalid JSON-LD in an exported page

The export validator found a block that is not valid JSON, has a raw `<`, is too big, or is malformed. A hand-written
`<script type="application/ld+json">` in a layout or Markdown file is the usual cause.

Fix: let `<JsonLd />` or a node write the block, or correct the JSON by hand. The message names the file and the block
number. As a last resort, set `ValidateExport = false`.
See [the export validator](xref:extensions/bevel-structureddata/validation#the-export-validator).

## BEVEL124: more than one Event

Google recommends event pages that focus on one event rather than schedules or listing pages. For distinct performances
with individual tickets, Google says to mark up each performance as a separate Event. Two or more Event nodes on a page
raise this warning, which is Bevel's advisory heuristic and not a Google rule.

Fix: put the Event on the page about that event, and not on a schedule or list page. Link to the event pages from the
list.

## No JSON-LD in development

You see no `<script type="application/ld+json">` in the page source.

- `BevelOptions.SiteUrl` is not set. Look for a [[BEVEL118]] warning in the log. A missing `SiteUrl` is the usual cause.
- `<StructuredData />` is not in the layout `<head>`, or the layout is not wrapped in `<StructuredDataScope>`. Without a
  scope, nodes find no graph and a warning says so.
- The page has no nodes and your options define no `SiteName` or `OrganizationName`.

## Two scripts on a page

You see two JSON-LD scripts. Either you placed two `<StructuredData />` components in the layout (the package warns), or
you also wrote a `<JsonLd />` by hand. Keep one `<StructuredData />` and let nodes add to it. `<StructuredData />` marks
its script with `data-bevel-structured-data`, and the export check fails a page with more than one marked graph
([[BEVEL123]]). A `<JsonLd />` or hand-written block has no mark, so it is allowed as a separate script and is still
validated.

## CSP blocks the script

Your Content Security Policy reports the script. A JSON-LD block is data, not executable JavaScript. A nonce is
ordinarily used to allow-list inline scripts or styles under CSP; add one only if your policy or tooling explicitly
requires it. If you need one, pass it with `<StructuredData Nonce="@nonce" />`.
See [Content Security Policy nonce](xref:extensions/bevel-structureddata/setup#content-security-policy-nonce)
and [MDN: nonce](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/nonce).

## Warnings about recommended properties

A summary like `12 recommended properties missing across 4 pages` appears on every export. Those warnings are [[BEVEL121]]
suggestions, not failures. Open the report, add what you can, and ignore the rest. The text of each is Google's own
guidance, pinned on [a known date](xref:extensions/bevel-structureddata/validation#pinned-google-guidance).

## Further reading

- [Structured data general guidelines](https://developers.google.com/search/docs/appearance/structured-data/sd-policies),
  Google
- [Rich Results Test](https://search.google.com/test/rich-results), Google
- [Schema Markup Validator](https://validator.schema.org/)
- [MDN: `<script>`](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/script)

## Related

- <xref:extensions/bevel-structureddata/validation>
- <xref:extensions/bevel-structureddata/visualizer>
- <xref:extensions/bevel-structureddata/setup>
- <xref:reference/diagnostics>
