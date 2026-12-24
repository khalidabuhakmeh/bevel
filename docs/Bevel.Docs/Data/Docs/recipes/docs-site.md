---
title: Build a docs site
description: See how this docs site is built with Bevel, from Markdown files and a build-time processor to Pagefind search and GitHub Pages.
order: 2
since: "0.3"
---

This recipe shows how the docs you are reading are built, so you can copy the approach for your own project. Run the
commands to see it locally.

```bash title="Terminal"
# live preview
dotnet watch --no-hot-reload --project docs/Bevel.Docs
# build, export, index, check links
./eng/docs-build.sh
```

You are reading a Bevel site. Its source is [`docs/Bevel.Docs`](https://github.com/khalidabuhakmeh/bevel/tree/main/docs/Bevel.Docs). This page shows how it works, so you can build a docs site of your own the same way.

The whole site is a Bevel app with no special tooling. Markdown files are a dataset. One processor turns them into
pages. A few routes show them.

<Screenshot Src="/img/recipes/docs-site-pipeline-light.png" Dark="/img/recipes/docs-site-pipeline-dark.png" Alt="Three-step docs build pipeline showing Markdown files under Data/Docs/ processed by DocsBuild with Markdig extensions and DOCSxxx checks, exported with WebP images and Pagefind search, and checked by lychee." Caption="How Bevel.Docs builds from Markdown files to a checked static site." />

## The content model

Every page is a Markdown file under `Data/Docs/`. One record describes it.

```csharp title="Data/DocPage.cs"
[DataSource("Docs", "Data/Docs/**/*.md")]
[DependsOn("Diagnostics")]
[DependsOn("Options")]
[PostProcess<DocsBuild>]
public sealed record DocPage(
    string Title,
    string Description,
    string Slug,
    string SourcePath,
    string RawMarkdown,
    int Order = 0,
    string? Since = null,
    // ... members the processor fills in
    string Kind = DocKind.Page,
    string Section = "",
    string Url = "",
    string BodyHtml = "");
```

The front matter fills the first block of members. Every member after `Order` is derived at build time. The folder is the
section, and the file name is the slug, so you never write either. [`CONTRIBUTING-DOCS.md`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/CONTRIBUTING-DOCS.md) lists
the front matter and every extension.

Two more datasets feed the reference pages:

- `Data/Options/*.yml` holds the options and MSBuild tables.
- `Data/Diagnostics/diagnostics.yml` holds one entry per `BEVELnnn` code.

`DocPage` depends on both with `[DependsOn]`, so they load first.

## The build-time processor

`[PostProcess<DocsBuild>]` runs once, after every page is loaded. It sees the whole list, so it can do work no single
page can.

::: steps

### Derive the structure

The processor reads each `SourcePath` and sets the kind (home, section, folder, page), section, slug, URL and edit link. A page
outside a section, a duplicate URL, or a section with no `_index.md` is reported as an error.

### Add generated pages

The processor adds one page for each diagnostic code, so `BEVEL012` lives at `/reference/diagnostics/bevel012/` with no `.md` file.
Bevel's own error messages link to those URLs.

### Render the Markdown

It renders every page's `RawMarkdown` to HTML with a shared Markdig pipeline. It collects the h2 and h3 headings for the
"On this page" list.

### Link the pages

It computes previous and next links in reading order across sections.
:::

The processor reports problems with `BevelLoadContext`, using `DOCS###` codes. They print in `dotnet build` with a file
and line.

| Code      | Problem                                           |
|-----------|---------------------------------------------------|
| `DOCS001` | Description longer than 160 characters (warning). |
| `DOCS002` | Empty title or description.                       |
| `DOCS003` | Pages nested more than two folders deep.          |
| `DOCS004` | A page outside a section folder.                  |
| `DOCS005` | Two pages with one URL.                           |
| `DOCS006` | A section or folder with no `_index.md`.          |

The same processor reads files outside `Data/`. A snippet include like `<<< @/samples/...` goes through
`ctx.ReadAllText`, which registers the file as a build input. Edit the sample and the prebuild runs again.

## Markdown extensions

The pipeline is Markdig's advanced extensions, YAML front matter, alert blocks, and custom containers, plus one class for each site feature in [`Data/Markdown/Extensions`](https://github.com/khalidabuhakmeh/bevel/tree/main/docs/Bevel.Docs/Data/Markdown/Extensions).
The Bevel.Docs app finds them by reflection, so adding one means adding a file.

| Extension          | What it gives you                                                                                       |
|--------------------|---------------------------------------------------------------------------------------------------------|
| Alerts             | `> [!NOTE]` and five more kinds (`TIP`, `IMPORTANT`, `WARNING`, `CAUTION`, `TRY`).                      |
| Steps, cards, tabs | `::: steps`, `::: cards`, `::: tabs`.                                                                   |
| Code blocks        | Title, line highlights, line numbers and diffs on a fence.                                              |
| Snippet includes   | `<<< @/path#region` pulls real code from the repo.                                                      |
| Tree blocks        | ` ```tree ` draws a file tree.                                                                          |
| Cross-references   | `[[BEVEL012]]` and `<xref:uid>`. A broken link fails the build.                                         |
| Badges             | `:since[0.3]` and `:badge[...]`.                                                                        |
| Components         | Allow-listed tags such as `<OptionsTable />`. See <xref:extensions/bevel-markdown/markdown-components>. |

An unknown alert, container, or component fails the build on purpose. See <xref:recipes/markdown-extensions> for how to
write your own.

## Razor components inside Markdown

The docs site embeds allow-listed Razor components in its Markdown pages, such as `<OptionsTable For="BevelOptions" />`
on the options reference. The site marks its components with `[MarkdownComponent]`, the `Bevel.Markdown` feature
(preview), and renders the Markdown at prebuild with `ComponentTags = Always`. An unknown tag or a bad parameter fails
the export with the file and line (`BEVELMD003` to `BEVELMD005`).
See <xref:extensions/bevel-markdown/markdown-components> for how it works and how to add it to your site.

## Routes

`Program.cs` maps four routes. They cover the home page, section landings, and pages one or two folders deep.

```csharp title="Program.cs"
app.MapStatic<HomePage>("/");
app.MapStatic<SectionLanding>(
    "/{Section}",
    (ISiteData data) =>
        data.Docs.Where(static p => p.Kind == DocKind.Section));
app.MapStatic<DocArticle>(
    "/{Section}/{Slug}",
    (ISiteData data) =>
        data.Docs.Where(static p =>
            p is { Kind: DocKind.Page, Folder: "" }));
app.MapStatic<DocArticle>(
    "/{Section}/{Folder}/{Slug}",
    (ISiteData data) =>
        data.Docs.Where(static p =>
            p is { Kind: DocKind.Page, Folder.Length: > 0 }));
```

The site also sets its origin, trailing-slash policy, and output folder in `DocsSiteOptions.cs`:

<<< @/docs/Bevel.Docs/DocsSiteOptions.cs#deploy-site title="DocsSiteOptions.cs"

Both `dotnet watch` and the production export serve from the root `/` (`https://getbevel.dev/`).

## The code block contract

The build emits a fixed HTML shape for every code block. The script reads that shape and adds the highlighting, line
numbers and the copy button. If the script does not run, you still get readable code.

```html title="Rendered HTML"
<figure class="code-block" data-lang="csharp">
    <figcaption class="code-block__header">…</figcaption>
    <pre class="code-block__pre" data-line-numbers
         data-highlight="3-5">
    <code class="language-csharp">…</code>
  </pre>
</figure>
```

The browser does the coloring with MicroLighter. See <xref:recipes/syntax-highlighting>.

## Search

[Pagefind](https://pagefind.app) indexes the exported HTML. The article element carries `data-pagefind-body`, and the
breadcrumb and other chrome carry `data-pagefind-ignore`. A search modal in `wwwroot/js/search.js` loads the index on
demand. See <xref:recipes/search-index>.

## Structured data

<Since Version="0.7" />

The Bevel docs site uses `Bevel.StructuredData` to describe each page as a `TechArticle` with a breadcrumb trail.
See <xref:extensions/bevel-structureddata>.

## The build pipeline

<Since Version="0.7" />

`eng/docs-build.sh` runs three steps in order. Pagefind runs inside the export, through the `Bevel.Pagefind` package.

```bash title="Terminal"
dotnet build "$PROJ" -c Release --nologo -v q
dotnet run --project "$PROJ" -c Release --no-build -- --bevel-build
"$ROOT/eng/link-check.sh" "$SITE"
```

1. **Build.** The prebuild reads the Markdown and fails on any `DOCS` or `BEVEL` error.
2. **Export and index.** `--bevel-build` renders every page into `artifacts/docs-site`, then the Pagefind step writes
   `artifacts/docs-site/pagefind/`.
3. **Check.** An offline link checker, [lychee](https://lychee.cli.rs), follows every internal link and fragment.

## Host it on GitHub Pages

The site is hosted on GitHub Pages at `https://getbevel.dev/` (with a `wwwroot/CNAME` file and `Docs:SiteUrl` set to
`https://getbevel.dev/`). The `artifacts/docs-site` folder is the root of the site.

> [!NOTE]
> This is a trimmed copy of the real workflow,
> [`.github/workflows/docs.yml`](https://github.com/khalidabuhakmeh/bevel/blob/main/.github/workflows/docs.yml). The real
> one also checks pull requests, caches NuGet, and builds the tutorial sample. Set **Settings → Pages → Source** to
> **GitHub Actions** once, or the deploy job fails.

```yaml title=".github/workflows/docs.yml"
name: docs
on:
    push:
        branches: [ main ]
permissions:
    contents: read
    pages: write
    id-token: write
jobs:
    deploy:
        runs-on: ubuntu-latest
        environment:
            name: github-pages
        steps:
            -   uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
            -   uses: actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0
                with:
                    dotnet-version: 10.0.x
            -   run: ./eng/docs-build.sh
            -   uses: actions/upload-pages-artifact@fc324d3547104276b827a68afc52ff2a11cc49c9 # v5.0.0
                with:
                    path: artifacts/docs-site
            -   uses: actions/deploy-pages@368f82528645a54fb793d4d04e342629a3f51346 # v5.0.1
```

See <xref:deploy/github-pages> for the full hosting steps.

## Related

- <xref:recipes/xml-api-docs>
- <xref:recipes/markdown-extensions>
- <xref:extensions/bevel-markdown/markdown-components>
- <xref:recipes/syntax-highlighting>
- <xref:recipes/search-index>
- <xref:reference/cli-and-environment>
