---
title: Check it
description: How the export validator checks every JSON-LD block, where the report files go, how Google guidance is pinned, and which outside tools to use.
order: 5
since: "0.7"
---

The export fails when a JSON-LD block is broken, so bad markup never reaches production. Read this to tune that check
and to find the report files.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelStructuredData(o =>
{
    o.ValidateExport = true;                       // default
    o.Diagnostics = StructuredDataDiagnostics.Summary; // default
    o.ReportDirectory = "obj/bevel";               // default
});
```

Bevel checks structured data twice. While a page renders, it reports problems with the nodes you wrote. After an export,
it re-reads every HTML file and validates the JSON-LD that is really on disk. Errors fail the export. Advice never does.

## The export validator

After the export finishes, the package walks the output folder and scans every `.html` and `.htm` file. It checks each
`<script type="application/ld+json">` block and fails the export with [[BEVEL123]] when a block is unsafe or invalid.

It looks for:

- Valid JSON that is no deeper than 64 levels.
- No raw `<` inside the block. The package escapes it as `\u003C`, so a raw one means something else wrote the block.
- At most 64 blocks per file, and 1 MB per block. Files over 16 MB are not validated and fail.
- Malformed or unterminated `<script>` tags, or a tag too large to read.
- The same `@id` used with different content on one page ([[BEVEL122]]).
- Missing required properties and malformed nodes from the Google rules ([[BEVEL120]]).

`<StructuredData />` marks its script with a `data-bevel-structured-data` attribute. A page with more than one such
graph fails the export check ([[BEVEL123]]). A `<JsonLd />` without that mark, or a hand-written block, is still
validated like any other block.

It never edits your output. It does not follow symbolic links and stays inside the export folder.

> [!NOTE]
> **Why it fails closed.** If the scanner cannot be sure about a block, it reports an error. A blocked deploy is a lot
> cheaper than JSON-LD that breaks a page or misleads a search engine. If you need to move on, set
> `ValidateExport = false`. You then own the check.

```csharp title="Turn it off"
builder.Services.AddBevelStructuredData(o =>
{
    o.ValidateExport = false;
});
```

## Diagnostics and report files

Errors and advice are different:

| Kind   | Codes                                                                | What happens                                                     |
|--------|----------------------------------------------------------------------|------------------------------------------------------------------|
| Error  | [[BEVEL118]], [[BEVEL119]], [[BEVEL120]], [[BEVEL122]], [[BEVEL123]] | The export fails. In development, the problem is logged.         |
| Advice | [[BEVEL121]], [[BEVEL124]]                                           | Logged and written to the report. Pages still render and export. |

[[BEVEL121]] means Google *recommends* a property you did not set, such as an article's `image`. Bevel never fills it in
for you. See [Troubleshooting](xref:extensions/bevel-structureddata/troubleshooting).

### Summary or Detailed

By default (`Summary`), an export logs one warning line with the top counts, for example
`12 recommended properties missing across 4 pages (Article.image ×4, ...)`. Development logs one notice. Each issue is
logged at Debug level.

Set `Detailed` to log every advisory issue as a warning:

```csharp title="Program.cs"
builder.Services.AddBevelStructuredData(o =>
{
    o.Diagnostics = StructuredDataDiagnostics.Detailed;
});
```

To see the per-issue lines without changing the setting, turn on Debug logging for the `Bevel.StructuredData` category.

### Report files

An export writes the full list to two files:

- `obj/bevel/structured-data-report.md`, for people. One table per page.
- `obj/bevel/structured-data-report.json`, for tools.

Change the folder with `ReportDirectory`. It is relative to the content root and must stay inside it ([[BEVEL119]]
otherwise). The files are never written to the export output, so they aren't published.

Both files hold only routes, codes, node `@id`s, property names and documentation links. They never hold your content
values.

Code that runs inside your app can read the same data through `IStructuredDataReport`:

```csharp title="Read the findings"
public sealed class ReportReader(IStructuredDataReport report)
{
    public int IssueCount() =>
        report.GetSnapshot().Pages.Sum(p => p.Issues.Count);
}
```

The snapshot includes `CheckedOn`, the date of the guidance below.

## In dev tools

<Since Version="0.7" />

In Development, the dev tools toolbar has a **Structured data** badge with the number of warnings and errors for the
page you are on. Open it to see each issue with its code, node, property and a link to the Google guidance. The
`/_bevel` page shows the whole site: pages with issues, errors, warnings, the issues by code and the top properties. The
data comes from the last export, so run `dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview` after a change.
The panel ID is `structureddata.report`. See <xref:help/dev-tools>.

## Pinned Google guidance

Which properties are "required" or "recommended" comes from Google's documentation, and Google changes it. Bevel keeps
those rules in one table inside the package, with the date it last compared them to Google's pages. It is **2026-12-03**
for this release.

- **Required** properties (an error) come from the "required" lists in Google's guides.
- **Recommended** properties (a warning) come from the "recommended" lists.
- A type Google does not define rich results for, such as `TechArticle`, gets only the recommended checks, borrowed from
  Article.

The table is refreshed by editing it and releasing a new package version, not at run time. Your build never calls
out to Google. A newer Google rule can therefore be missing from an older package. Read the date in the report, and
compare it with [Google's updates page](https://developers.google.com/search/updates).

## Test with outside tools

The package checks structure. Only a search engine's own tools can tell you whether a page is eligible.

::: cards

- [Rich Results Test](https://search.google.com/test/rich-results){icon=rule} — Google: is this page eligible for a rich
  result?
- [Schema Markup Validator](https://validator.schema.org/){icon=rule} — Checks markup against the schema.org vocabulary.
  It does not determine eligibility for a particular search feature or consumer.
- [Google structured data overview](https://developers.google.com/search/docs/appearance/structured-data){icon=search} —
  Google's structured data overview, including how Search Console reports rich results after indexing.
  :::

- The Rich Results Test checks Google eligibility. It does not check site names
  ([site names](https://developers.google.com/search/docs/appearance/site-names)).
- The Schema Markup Validator checks markup against the schema.org vocabulary; it does not determine eligibility for a
  particular search feature or consumer.
- Passing either one does not guarantee a rich result
  ([Google intro](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data)).
- Both test the live or pasted page. Preview deployments behind a login cannot be fetched.

## Further reading

- [Rich Results Test](https://search.google.com/test/rich-results), Google
- [Schema Markup Validator](https://validator.schema.org/)
- [Structured data overview](https://developers.google.com/search/docs/appearance/structured-data), Google
- [General structured data guidelines](https://developers.google.com/search/docs/appearance/structured-data/sd-policies),
  Google
- [Search Central updates](https://developers.google.com/search/updates)

## Related

- <xref:extensions/bevel-structureddata/troubleshooting>
- <xref:extensions/bevel-structureddata/setup>
