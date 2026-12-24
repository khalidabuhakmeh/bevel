---
title: Bevel.Pagefind
description: Add full-text search to your static site with the optional Bevel.Pagefind package. It indexes your export with Pagefind and adds a drop-in search component.
order: 4
since: "0.7"
---

A static site has no server to search, so Bevel.Pagefind builds the index after the export and gives you a search box
that reads it in the browser.

```bash title="Terminal"
dotnet add package Bevel.Pagefind
```

```csharp title="Program.cs"
using Bevel.Pagefind;

builder.Services.AddBevelPagefind(o => o.ForceLanguage = "en");
```

```razor title="Components/Layout.razor" nocompile
@using Bevel.Pagefind

<PagefindSearch />
```

Export as usual. Bevel writes the search index to `pagefind/` inside the output folder:

```bash title="Terminal"
dotnet run -- --bevel-build
```

[Pagefind](https://pagefind.app) is a search engine for static sites. Pagefind reads exported HTML and writes a small
index next to it. The browser loads only the parts of the index it needs, so search works on any static host.

<Screenshot Src="/img/bevel-pagefind/search-pipeline-light.png" Dark="/img/bevel-pagefind/search-pipeline-dark.png" Alt="Three-stage pipeline diagram for Bevel.Pagefind. At export, Pagefind indexes 220 pages and 8,575 words in 130 ms into a 2 MB static pagefind folder split into 48 KB JS, 60 KB WASM, 4 KB metadata, 448 KB chunked word index, and 968 KB result fragments. In the browser, typing a query fetches only matching chunks without a search server." Caption="From exported HTML to a chunked static index read in the browser." />

`Bevel.Pagefind` is opt-in. Core Bevel never runs an indexer, never downloads binaries, and has no search dependency.
When you add the package, it runs after each successful export, finds a Pagefind binary you can trust, and indexes the
output. The binary is downloaded and verified, not shipped inside the package.

> [!NOTE]
> **Preview.** The package is young, and its API may change before 1.0. The package is tested with Pagefind `1.6.0`.

## Add the search box

`<PagefindSearch />` renders Pagefind's own search UI. Put it in your layout or any page.

<Screenshot Src="/img/bevel-pagefind/search-modal-light.png" Dark="/img/bevel-pagefind/search-modal-dark.png" Alt="Capture of the Bevel docs search dialog opened with Command-K and searching for minify. Matching pages appear with highlighted match prefixes, breadcrumbs, excerpts, and keyboard hints for arrow keys, Enter, and Escape at the bottom." Caption="The Bevel docs search dialog querying the exported Pagefind index (styled with site CSS; default Pagefind UI renders its own styles)." />

```razor title="Components/Layout.razor" nocompile
@using Bevel.Pagefind

<PagefindSearch Placeholder="Search the blog" />

<PagefindSearch Id="site-search-modal"
                Mode="PagefindSearch.PagefindSearchMode.Modal" />
```

| Parameter            | Default                                      | What it does                                                                                                                                               |
|----------------------|----------------------------------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Mode`               | `Searchbox`                                  | `Searchbox` is an input with a results dropdown. `Modal` renders a trigger button that opens a full search dialog.                                         |
| `Placeholder`        | Pagefind's translated text                   | Placeholder text of the input or button.                                                                                                                   |
| `UnavailableMessage` | `Search is available on the published site.` | Shown instead of the UI when the index cannot be loaded.                                                                                                   |
| `Nonce`              | none                                         | A Content-Security-Policy nonce for the inline script. See [Troubleshooting](xref:extensions/bevel-pagefind/troubleshooting#csp-blocks-the-search-script). |
| `Id`                 | `bevel-pagefind`                             | Id of the container element. Give each instance on a page its own id.                                                                                      |

Any other attribute you add, such as `class`, goes on the container `div`.

## Choose what Pagefind indexes

Pagefind has its own attributes. You use them directly in your markup. Bevel adds nothing on top.

```razor title="Components/PostPage.razor" nocompile
<article data-pagefind-body>
    <nav data-pagefind-ignore>@Breadcrumb</nav>
    <span data-pagefind-filter="section">Blog</span>
    <h1 data-pagefind-meta="title">@Post.Title</h1>
    @Body
</article>
```

Once any page has `data-pagefind-body`, Pagefind indexes only the pages that have one. See the Pagefind guides for [`data-pagefind-body` and `data-pagefind-ignore`](https://pagefind.app/docs/indexing/), [filters](https://pagefind.app/docs/filtering/), and [metadata](https://pagefind.app/docs/metadata/). To change selectors for the whole site, use `RootSelector` and `ExcludeSelectors` in the [options](xref:extensions/bevel-pagefind/options).

`<PagefindSearch />` marks itself with `data-pagefind-ignore`, so the search box is not indexed.

## Where the index lives

The index goes to `{PathBase}/pagefind/`. If you host your site under `/blog`, the files are in `/blog/pagefind/`.
Change the folder name with `OutputSubdirectory`.

Pagefind writes result links relative to the export root, so it needs the path base to build them. `<PagefindSearch />`
sets `base-url` for you from your Bevel path base. If you build your own search UI with the Pagefind JavaScript API, set
`baseUrl` yourself, the way the docs site's `search.js` does:

```javascript title="wwwroot/js/search.js" nocompile
// base is your path base with a trailing slash, such as "/blog/"
var base = document.documentElement.dataset.base || "/";
var pagefind = await import(base + "pagefind/pagefind.js");
await pagefind.options({baseUrl: base});
```

## What happens at export

Pagefind runs after Bevel writes your site. Four steps run in order:

::: steps

### Bevel writes your site

The export finishes first. If it fails, Pagefind does not run.

### Bevel finds a binary

Lookup checks your explicit path first, then a verified cached copy, or downloads the pinned release and verifies its SHA-256.
See [Binary](xref:extensions/bevel-pagefind/binary).

### Pagefind indexes the output

Bevel starts it with the managed flags (`--site`, `--output-subdir` and your options) in an empty temporary folder with
every `PAGEFIND_*` variable removed. A `pagefind.yml` file in your project is ignored on purpose. All Pagefind settings come
through [options](xref:extensions/bevel-pagefind/options).

### Bevel keeps a development copy

It copies the index to `obj/bevel/pagefind-dev` so search works under `dotnet watch`.
See [Development](xref:extensions/bevel-pagefind/development).
:::

Pick where to go next:

::: cards
- [Development](xref:extensions/bevel-pagefind/development){icon=build} — Search under `dotnet watch` and how to refresh the dev index.
- [Options](xref:extensions/bevel-pagefind/options){icon=tune} — Every option, the `BEVEL_PAGEFIND_*` environment variables, and precedence.
- [Binary](xref:extensions/bevel-pagefind/binary){icon=download} — The pinned version, cache, CI, offline builds, and version overrides.
- [Troubleshooting](xref:extensions/bevel-pagefind/troubleshooting){icon=help} — [[BEVEL111]] to [[BEVEL117]] and common search problems.
:::

## Related

- <xref:recipes/search-index>
- <xref:deploy/exporting>
