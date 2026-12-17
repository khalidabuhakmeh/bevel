---
title: Search your site
description: Add search to a static Bevel site with a JSON search index you write, or with Pagefind run after the export.
order: 5
since: "0.1"
---

A static site can search without a server. This recipe shows the small JSON index you write yourself, and when Pagefind
is the better choice.

```csharp title="Program.cs"
app.MapStatic(
    "/search-index.json",
    (ISiteData data, ISiteLinks links) =>
        BevelResults.Json(data.Posts.Select(p => new
        {
            p.Title,
            p.Summary,
            Url = links.To(p)
        })));
```

You have two ways to search a static site. Write a JSON file of your content and filter it in the browser, or index the
exported HTML with Pagefind. Pick the JSON file for a small site you control. Pick Pagefind for full-text search over
every page; the `Bevel.Pagefind` package does the setup.

## Option 1: a JSON search index

A route that returns `BevelResults.Json(...)` exports as a file. The sample blog does this.

<<< @/samples/Bevel.SampleBlog/Program.cs#search-index

The route becomes `/search-index.json` in the export. `links.To(p)` gives each post its real URL, with your path base
applied.

::: steps

### Choose what to index

Include what a reader types. Titles, summaries, tags and the first paragraph work well. Leave out the whole body unless
your site is small. The sample adds `Excerpt`, which a processor fills.

### Load it in the browser

Fetch the file once, then filter in memory. Use `Links.Asset` so the URL has your path base.

```javascript title="wwwroot/js/search.js"
const response = await fetch(indexUrl);
const posts = await response.json();
const find = q => posts.filter(p =>
    [p.title, p.summary, p.excerpt, ...p.tags]
        .join(" ").toLowerCase().includes(q.toLowerCase()));
```

Hand the URL to the script from your layout, so it carries the path base:

```razor title="Components/Layout/MainLayout.razor" nocompile
<script type="module" src="@Links.Asset("/js/search.js")"
        data-index="@Links.Asset("/search-index.json")"></script>
```

```javascript title="wwwroot/js/search.js"
const indexUrl = document
    .querySelector("script[data-index]").dataset.index;
```

### Keep it out of the sitemap

If you generate a sitemap with `MapSitemap()`, it skips non-HTML routes such as `.json` for you.
:::

> [!NOTE]
> The sample also maps a live `GET /api/search`. It is a normal ASP.NET Core endpoint, so it only works when the app
> runs. It is not exported and a static host cannot serve it. Use the JSON file for static hosting.

## Option 2: Pagefind

[Pagefind](https://pagefind.app) reads your exported HTML and writes a search index next to it, in `<site>/pagefind/`.
Your page loads the index on demand. The output is static files, so it works on any host.

::: tabs

### Bevel.Pagefind

<Since Version="0.7" />

The optional `Bevel.Pagefind` package runs Pagefind for you after each export and gives you a search box to drop into a
layout. It downloads a pinned Pagefind release and checks its SHA-256 first.

```bash title="Terminal"
dotnet add package Bevel.Pagefind
```

<<< @/samples/Bevel.SampleBlog/Program.cs#pagefind

Add the component where the search box belongs. The sample puts it in the masthead:

<<< @/samples/Bevel.SampleBlog/Components/MainLayout.razor#pagefind-search

Mark the content you want indexed with `data-pagefind-body` (see below), then export. The index lands in `pagefind/`
under the output folder. See <xref:extensions/bevel-pagefind> for setup, <xref:extensions/bevel-pagefind/options> for
every option and <xref:extensions/bevel-pagefind/development> for search under `dotnet watch`.

### In an export step

<Since Version="0.3" />

Bring your own Pagefind. Bevel runs your steps after the export has written its files, so you can register one that
starts any Pagefind binary you installed.

```csharp title="Program.cs"
using System.Diagnostics;

builder.AddBevel(options =>
{
    options.AfterExport.Add(async (context, cancellationToken) =>
    {
        var start = new ProcessStartInfo("pagefind")
        {
            RedirectStandardOutput = true
        };
        start.ArgumentList.Add("--site");
        start.ArgumentList.Add(context.OutputDirectory);

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException(
                "Could not start pagefind.");
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"pagefind exited with {process.ExitCode}.");
    });
});
```

A step that throws fails the export, and `--bevel-build` exits with code 1. `context.OutputDirectory` is the folder that
was just written. For a step with its own dependencies, register a class instead:

```csharp title="Program.cs" nocompile
builder.Services.AddBevelExportStep<PagefindStep>();
```

### In a script or CI

Run Pagefind after the export in your build script, and point it at the exported output directory, not at source assets.

```bash title="your build script"
dotnet run -c Release -- --bevel-build --bevel-out artifacts/site
pagefind --site artifacts/site
```

You own the download and the version. This is the manual route that `Bevel.Pagefind` replaces.
:::

### Mark what to index

Pagefind indexes only what sits inside `data-pagefind-body`. Mark the article, skip parts such as a breadcrumb, and add
a filter:

```razor title="Components/PostPage.razor" nocompile
<article data-pagefind-body>
  <nav data-pagefind-ignore>@Breadcrumb</nav>
  <span data-pagefind-filter="section">Blog</span>
  @ChildContent
</article>
```

This site does the same in [
`DocArticle.razor`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/Components/DocArticle.razor).

### Serve the index under a path base

Pagefind writes to `pagefind/` at the root of the export. Your site is hosted under `PathBase`, so the browser must load
the index from there:

```javascript title="wwwroot/js/search.js"
const base = document.querySelector("script[data-index]")
    .dataset.base; // e.g. "/repo"
const pagefind = await import(`${base}/pagefind/pagefind.js`);
```

This site's search script finds its base from the page. See [
`search.js`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/wwwroot/js/search.js).

> [!NOTE]
> **Why it works this way.** Core Bevel has no search indexer. A static export is plain files, so any tool that reads
> files can index it. The opt-in `Bevel.Pagefind` package does this for Pagefind. The export step gives you a place to run
> any other tool, and a failed step fails the build.

> [!TIP]
> Pagefind runs on the exported files, so a plain `dotnet watch` has no index of its own. With `Bevel.Pagefind`,
> Development serves the last built index. Rebuild it with
> `dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview`. See <xref:extensions/bevel-pagefind/development>.

## Related

- <xref:extensions/bevel-pagefind>
- <xref:recipes/docs-site>
- <xref:recipes/blog>
- <xref:BevelOptions.AfterExport>
