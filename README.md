![Bevel](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/bevel-logo.svg)

# Bevel

Bevel adds static pages to an ASP.NET Core app. Your pages are Razor components (`.razor`). Your content lives in files under `Data/` (Markdown, JSON, YAML, XML, or C# loaders). Bevel reads those files at build time and turns them into typed C# data.

While you develop, the app renders pages live. When you are ready, one command writes plain HTML files you can host anywhere.

## How it works

![Diagram: files under Data/ go through a build-time data step into a typed ISiteData. Razor pages mapped with MapStatic read it and render live while developing or as static files on export.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/how-it-works.svg)

- A dataset is one named collection of content, such as `Posts` or `Authors`. You declare it with a C# record and a `[DataSource]` attribute.
- The data step runs during `dotnet build`. It reads every dataset, checks it, and generates `ISiteData`, an interface with one typed property per dataset. (The MSBuild target behind it is called `BevelPrebuild`, so you will also see "prebuild" in file and property names.)
- Your pages read `ISiteData` and you route them with `MapStatic`.
- An export renders every mapped page and writes the result to disk as static files.

## Contents

- [Requirements and install](#requirements-and-install)
- [Quickstart](#quickstart)
  - [Manual setup](#what-the-template-creates--manual-setup)
- Your data: load files into typed C# at build time
  - [Datasets and formats](#datasets-and-formats)
  - [Markdown](#markdown)
  - [Nested folders](#nested-folders)
  - [Required values and `[Unique]`](#required-values-and-unique)
  - [References](#references)
  - [Groups](#groups)
  - [Processors](#processors)
  - [Removing items and drafts](#removing-items-and-drafts)
  - [Build environment](#build-environment)
  - [Loaders and build-time services](#loaders-and-build-time-services)
- Your pages: route and render that data
  - [One page per item](#one-page-per-item)
  - [Paging](#paging)
  - [Links between pages](#links-between-pages)
  - [RSS, sitemaps and other files](#rss-sitemaps-and-other-files)
  - [Route metadata](#route-metadata)
  - [Images next to posts](#images-next-to-posts)
- Building and publishing: export, serve and tune your site
  - [Exporting](#exporting)
  - [Development and production](#development-and-production)
  - [Hosting under a sub-path](#hosting-under-a-sub-path)
  - [Authorization and exported files](#authorization-and-exported-files)
  - [Fast rebuilds and `dotnet watch`](#fast-rebuilds-and-dotnet-watch)
  - [Export performance](#export-performance)
  - [See what Bevel processed](#see-what-bevel-processed)
- [Reference](#reference)
  - [Options](#options)
  - [MSBuild properties](#msbuild-properties)
  - [Command line and environment](#command-line-and-environment)
  - [Diagnostics](#diagnostics)
- [Troubleshooting](#troubleshooting)
- [The sample](#the-sample)
- [Contributing](#contributing)
- [Releasing](#releasing)
- [License](#license)

## Requirements and install

You need the .NET 10 SDK or later and an ASP.NET Core project that uses the Web SDK (`Microsoft.NET.Sdk.Web`).

```sh
dotnet add package Bevel
```

Bevel is pre-1.0, so APIs may still change between minor versions. Check the [changelog](CHANGELOG.md) when you upgrade.

## Quickstart

Install the templates and create a site:

```sh
dotnet new install Bevel.Templates
dotnet new bevel -n MySite            # minimal site; or: dotnet new bevel-blog -n MyBlog
cd MySite
dotnet watch                          # live pages while you edit
dotnet run -c Release -- --bevel-build   # static export into wwwroot/ (Release drops drafts)
```

Export with `-c Release`: a Debug build runs build-time code as `Development`, which keeps drafts (see [Removing items and drafts](#removing-items-and-drafts)). `dotnet watch` runs Debug, so drafts stay visible while you write.

Template options:

| Option | Templates | Meaning |
| :--- | :--- | :--- |
| `--site-title "My Site"` | `bevel`, `bevel-blog` | Site title (keep it JSON/YAML-safe: no double quotes or backslashes). |
| `--base-path /repo` | `bevel`, `bevel-blog` | Sets `BevelOptions.PathBase` for hosting under a sub-path such as GitHub project pages. |
| `--no-sample-content` | `bevel-blog` | Only one `welcome.md` starter post instead of the sample posts. |

Each template references the `Bevel` package version it shipped with. A GitHub Pages workflow option is planned.

### What the template creates / manual setup

This walkthrough starts from nothing and ends with `wwwroot/index.html`; it is what the `bevel` template sets up for you. Replace `MySite` with your project name wherever it appears in a namespace.

1. Create an app.

```sh
mkdir MySite && cd MySite
dotnet new web -n MySite -f net10.0 -o .
dotnet add package Bevel
```

2. Add data. Bevel loads anything under `Data/` at build time. Create `Data/Site/site.json`:

```json
{ "title": "My Site" }
```

Next to it, create `Data/Site/SiteInfo.cs`. The attribute names the dataset (`Site`) and points at the file, relative to this `.cs` file:

```csharp
namespace MySite.Data.Site;

[DataSource("Site", "./site.json")]
public sealed record SiteInfo(string Title);
```

When you build, Bevel generates an `ISiteData` interface with a `Site` property of type `SiteInfo`.

3. Add a page. Create `_Imports.razor` in the project root:

```razor
@using Microsoft.AspNetCore.Components.Web
@using Bevel
```

Then create `Pages/HomePage.razor`:

```razor
@inject ISiteData Data
<html>
<head><title>@Data.Site.Title</title></head>
<body><h1>@Data.Site.Title</h1></body>
</html>
```

4. Map the page. Replace `Program.cs`:

```csharp
using MySite.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();

var app = builder.Build();
app.MapStatic<HomePage>("/");
app.Run();
```

5. Run it.

```sh
dotnet run
```

Open the URL it prints. In the Development environment the page renders live. Edit `HomePage.razor` or `site.json`, rebuild (or use `dotnet watch`), and refresh.

6. Export it.

```sh
dotnet run -- --bevel-build
```

This renders every mapped page and writes `wwwroot/index.html`. The app binds no port and exits when it is done. Copy `wwwroot` to any static host. Bevel also writes `wwwroot/.bevel-output.json`, a manifest of the files it wrote. You can leave it out of your upload.

## Your data

### Datasets and formats

Put a `[DataSource]` attribute on a record to declare a dataset. The file extension picks the format: `.json`, `.yaml`/`.yml`, `.xml`, or `.md`/`.markdown`.

```csharp
[DataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);
```

- A JSON or YAML array becomes `IReadOnlyList<T>`. An object becomes `T`.
- Paths starting with `./` or `../` are relative to the `.cs` file that holds the attribute.
- A folder holds Markdown documents.
- Add `OrderBy = "Date desc, Title"` to sort any list dataset.

More: [declaring datasets and paths](docs/reference.md#declaring-datasets), [the data graph](docs/reference.md#the-data-graph).

### Markdown

Put `.md` files in a folder and write a record that matches the front matter:

```csharp
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug, string Title, DateOnly Date, string Summary, string RawMarkdown);
```

```markdown
---
title: Hello
date: 2026-01-05
summary: My first post.
---
Body text in **Markdown**.
```

Bevel reads the front matter and the raw body. It does not turn Markdown into HTML. How you render it is up to you.

- Besides the front matter, Bevel fills `Slug` (the file name, or `slug:` in the front matter), `SourcePath` (the file's path) and `RawMarkdown` (the body without the front matter). Declare only the ones you need.
- `RawMarkdown` and front matter are always LF, and slugs are NFC-normalized (not lowercased), so output is the same on every OS.
- Front matter keys that match no member are ignored. To drop drafts, see [Removing items and drafts](#removing-items-and-drafts).
- If a record declares `Html`, `Excerpt`, `WordCount`, `ReadingMinutes` or `Headings`, the build fails with `BEVEL080` unless the front matter supplies that key. To compute such a value at build time, use a [processor](#processors).

To render `RawMarkdown`, add `Markdig` to your project and write `Components/Markdown.razor`:

```razor
@using Markdig

@((MarkupString)Markdig.Markdown.ToHtml(Content, Pipeline))

@code {
    static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    [Parameter, EditorRequired] public string Content { get; set; } = "";
}
```

Use it on a page with `<Markdown Content="@Post.RawMarkdown" />`. Syntax highlighting, extensions and a table of contents are decisions for this component, not for Bevel.

More: [Markdown binding](docs/reference.md#markdown-binding).

### Nested folders

Use `**` to read Markdown (or any list file type) from the folders below the one you name:

```csharp
[DataSource("Guides", "./**/*.md")]
public sealed record Guide(string Slug, string Title, string SourcePath, string RawMarkdown);
```

- `./*.md` reads one folder only.
- Files are sorted by their path, so the order is stable.
- `SourcePath` is the path relative to the folder before the wildcard, with `/` separators, for example `intro/index.md`.
- A file named `index.md` (or `index.markdown`) below the root gets the name of its folder as its slug. `intro/index.md` has the slug `intro`. A `slug:` in the front matter still wins. An `index.md` at the root keeps the slug `index`.

`intro.md` next to `intro/index.md` gives two items with the slug `intro`. Bevel does not check this for you. Add `[Unique]` (next section) to catch it.

### Required values and `[Unique]`

Every format is strict. A value without a default and without `?` is required, and a missing one fails the build (`BEVEL092`). Give the parameter a default (`string Summary = ""`) or make it nullable (`string? Summary`) to make it optional.

`[Unique]` requires a member's value to be unique across a list dataset:

```csharp
public sealed record Guide([Unique(IgnoreCase = true)] string Slug, string Title, string SourcePath, string RawMarkdown);
```

- A duplicate fails the build with `BEVEL079`.
- `[Unique]` works on any member of any list dataset (Markdown, JSON, YAML, XML). It checks the final values, after processors. Null values are skipped.
- Without `IgnoreCase`, `Intro` and `intro` are different values, but Bevel warns (`BEVEL089`), because file names and URLs built from them overwrite each other on Windows and macOS. Use `IgnoreCase = true` for slugs.

More: [required and optional values](docs/reference.md#required-and-optional-values), [unique values](docs/reference.md#unique-values).

### References

`[Reference]` links a member to an item in another dataset by key:

```csharp
public sealed record BlogPost(
    string Slug, string Title,
    [Reference("Authors")] Author Author);
```

The key comes from `authorId` in the front matter (or `author`), and matches the target's `Id`. With `authorId: ada`, `post.Author` is the same `Author` instance that is in `Data.Authors`.

- A missing or unknown key fails the build.
- Bevel orders datasets by their dependencies for you.
- A dataset cannot reference itself (`BEVEL094`). For related posts, store the keys and look them up when the page renders:

```csharp
public sealed record BlogPost(
    [property: Unique] string Slug, string Title, string[]? RelatedSlugs = null);
```

```razor
@foreach (var related in Data.Posts.Where(p => Post.RelatedSlugs?.Contains(p.Slug) == true)) { <a>@related.Title</a> }
```

More: [references](docs/reference.md#references).

### Groups

Put a grouping attribute on a property and Bevel builds a dataset of groups from it, such as tags, categories or an archive by month:

```csharp
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug, string Title,
    [GroupBy("Tags")] string[] Tags,
    [GroupBy("Categories")] string Category,
    [GroupByDate("Archive", GroupPeriod.Month)] DateOnly Date,
    [GroupByFlag("Highlights", "Featured", "More posts")] bool Featured);
```

Groups hang off the dataset they come from. Map one page per group like any other items:

```csharp
app.MapStatic<TagPage>("/tags/{Slug}", (ISiteData data) => data.Posts.Tags);
app.MapStatic<CategoryPage>("/categories/{Slug}", (ISiteData data) => data.Posts.Categories);
```

- Each group has `Text`, `Slug`, `Count`, `Keys` and `Items`. `Items` are the same instances as `data.Posts`.
- Bevel generates the group types, nested in a static class named after the item type. A page takes `BlogPostGroups.Tag`:

```razor
@code {
    [Parameter, EditorRequired] public BlogPostGroups.Tag Tag { get; set; } = default!;
}
```

- `data.Posts` is still a list of posts. It is a generated `PostsCollection` that also has the group properties.
- Pick the attribute that matches the property. `[GroupBy]` takes text (a `string` or a list of strings), `[GroupByDate]` takes dates, `[GroupByFlag]` takes a `bool`.
- Link to a group with `Links.To(group)`, so slugs and date formats always match. Do not build the URL from the text yourself:

```razor
@foreach (var tag in Data.Posts.Tags.Where(t => Post.Tags.Contains(t.Text)))
{
    <a href="@Links.To(tag)">#@tag.Text</a>
}
```

To go from a post to its category, find the group that holds it: `Links.To(Data.Posts.Categories.First(c => c.Items.Contains(Post)))`.

For anything else, write a grouper. It returns zero or more keys for a value:

```csharp
public sealed class ReadingTimeGrouper : IGrouper<int, ReadingTime>
{
    public IEnumerable<GroupKey<ReadingTime>> GetGroups(int minutes)
    {
        var size = minutes <= 3 ? ReadingTime.Quick : ReadingTime.Long;
        yield return new(size, size == ReadingTime.Quick ? "Quick reads" : "Long reads");
    }
}

public sealed record BlogPost(..., [GroupBy<ReadingTimeGrouper>("ReadingTimes")] int ReadingMinutes);
```

Groupers are created from your [build-time services](#loaders-and-build-time-services), so they can take dependencies. Their types must live under `Data/`.

More: [every group option, generated types, slugs and groupers](docs/reference.md#groups).

### Processors

A processor computes a value at build time from another member. Bevel ships none. You write them, so you choose the library.

For one member, mark it with `[Process<T>(nameof(Source))]` and write an `IProcessor<TSource, TResult>`:

```csharp
public sealed class WordCounter : IProcessor<string, int>
{
    public int Process(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
}

public sealed record BlogPost(
    string Slug, string RawMarkdown,
    [Process<WordCounter>(nameof(RawMarkdown))] int WordCount = 0);
```

To set several members in one pass, put `[Process<T>]` on the record and write an `IProcessor<TItem>`. It gets the item and returns a copy, or `ProcessResult.Remove` to drop it. For example, to get the word count and reading time from one parse:

```csharp
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
[Process<PostStats>]
public sealed record BlogPost(
    string Slug, string Title, DateOnly Date, string RawMarkdown,
    int WordCount = 0, int ReadingMinutes = 0);

public sealed class PostStats(IBlogMarkdown markdown, IReadingTimeCalculator time) : IProcessor<BlogPost>
{
    public ProcessResult<BlogPost> Process(BlogPost post)
    {
        var words = markdown.CountWords(post.RawMarkdown);
        return post with { WordCount = words, ReadingMinutes = time.Minutes(words) };
    }
}
```

![Diagram: the data step reads files, binds them to records, runs processors that can remove items, then applies OrderBy, [Unique], references and groups, and writes a snapshot.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/data-step.svg)

- Order: bind the file, then member processors, then record processors (lowest `Order` first, then the order you wrote them), then `OrderBy`, `[Unique]`, references, groups and later datasets. All of them see the processed values.
- A processed value replaces whatever the file or front matter says.
- A processor can take constructor dependencies from your [build-time services](#loaders-and-build-time-services). Its type must live under `Data/`.
- Processors are synchronous. A processor that throws, or a record processor that returns `null` (or a result holding `null`), fails the build.
- A member processor cannot read another processed member, and a member cannot have both `[Reference]` and `[Process]`.
- After all processors ran, a non-nullable reference member that is still `null` fails with `BEVEL092`.
- A processor runs at build time and its output is embedded in the generated code, like any dataset. It cannot use `ISiteLinks`. If a value needs links, or you would rather not store it, compute it in your component.

Processor diagnostics are `BEVEL081` to `BEVEL088` and `BEVEL093`, listed in [docs/diagnostics.md](docs/diagnostics.md). More: [processors](docs/reference.md#processors).

### Removing items and drafts

Return `ProcessResult.Remove` from a record processor to drop an item. Both `return post with { ... };` and `=> cond ? ProcessResult.Remove : post;` compile.

Bevel has no built-in draft handling. Give the record a `Draft` member (`draft: true` in the front matter binds to it) and drop drafts yourself with a record processor. This one keeps drafts only in Development:

```csharp
[Process<DropDrafts>]
public sealed record BlogPost(string Slug, string Title, bool Draft = false);

public sealed class DropDrafts(IHostEnvironment env) : IProcessor<BlogPost>
{
    public ProcessResult<BlogPost> Process(BlogPost post)
        => post.Draft && !env.IsDevelopment() ? ProcessResult.Remove : post;
}
```

> **Warning:** a Debug build runs build-time code as `Development` (see [Build environment](#build-environment)). So `dotnet run -- --bevel-build`, or an export from a Debug build, includes drafts. Export from a Release build, or set `BevelEnvironment` (or `ASPNETCORE_ENVIRONMENT`) to `Production`. Using `!IsDevelopment()` rather than `IsProduction()` keeps drafts out of Staging and preview builds too. To never publish drafts, skip the environment check and always return `ProcessResult.Remove` for them.

- A removed item is gone. Later record processors do not run for it, and it is absent from the data, groups and `[Unique]` checks.
- A reference to a removed item fails the build and names the processor that removed it.
- Removal is not allowed in a single-object dataset (`BEVEL093`), and member processors cannot remove.

### Build environment

Build-time code (processors, loaders, `appsettings.{Environment}.json`) runs under one environment name. Bevel picks the first of these that is set:

1. `ASPNETCORE_ENVIRONMENT`
2. `DOTNET_ENVIRONMENT`
3. The `BevelEnvironment` MSBuild property (`Development` for Debug builds, else `Production`)

Bevel resolves the name in MSBuild once, passes it to the data step, and treats it as an input. Changing it (for example `ASPNETCORE_ENVIRONMENT=Staging dotnet build`) reruns the step, and switching back reruns it again.

The generated data records that environment. Exporting data built for `Development` logs a warning, because things meant only for Development (such as drafts) may be in it. Build with `-c Release` or set `ASPNETCORE_ENVIRONMENT=Production` to export production data.

### Loaders and build-time services

Write a loader when a dataset does not come from a file: you combine datasets, compute values, or call a database. A loader implements `IBevelDataLoader<T>`. Use `[DependsOn]` to run it after other datasets:

```csharp
[DependsOn("Posts")]
public sealed class PostCountLoader : IBevelDataLoader<int>
{
    public string Name => "PostCount";

    public Task<int> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(context.Get<IReadOnlyList<BlogPost>>("Posts").Count);
}
```

The output is `data.PostCount` in any page.

Loaders can take constructor dependencies. Write a `Data/DataStartup.cs` that implements `IBevelDataStartup`, register your services there, and call the same method from `Program.cs`:

```csharp
public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        => services.AddBlogServices(configuration);
}
```

- Processors and groupers use the same services.
- The build needs access to whatever the loaders use, such as a database. Loader output is embedded in generated code, so never put secrets into a dataset.
- Types and packages a loader uses must be declared under `Data/` or be package references, because the data step compiles only `Data/**/*.cs`.

The data step skips itself when no input changed, so tell Bevel which files a loader reads:

- Files read through `context.Read*Async` helpers (`ReadJsonAsync`, `ReadYamlAsync`, `ReadMarkdownAsync`, `ReadXmlAsync` and their directory variants) are tracked automatically.
- A file you read yourself needs `context.RegisterInputFile(path)`. Use `RegisterInputDirectory` for a folder whose listing you read, and `RegisterRecursiveInputDirectory` when you read it recursively, so added and removed files count too.
- Databases and APIs cannot be tracked. Set `BevelPrebuildAlwaysRun` (see [Fast rebuilds](#fast-rebuilds-and-dotnet-watch)).
- Do not decide anything from the clock, such as `DateTime.Now`. The data is built once and frozen, and an incremental build reuses it, so a "supported until" check goes stale. Store the answer in the data instead.

```csharp
public sealed class CountriesLoader : IBevelDataLoader<IReadOnlyList<string>>
{
    public string Name => "Countries";

    public Task<IReadOnlyList<string>> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var path = context.ResolvePath("Data/Countries/countries.txt");
        context.RegisterInputFile(path); // we read the file ourselves, so register it
        return Task.FromResult<IReadOnlyList<string>>(File.ReadAllLines(path));
    }
}
```

For example, a loader can read a CSV with CsvHelper. See [a full CSV loader](docs/reference.md#example-a-csv-loader). More: [build-time services](docs/reference.md#build-time-services), [incremental builds](docs/reference.md#incremental-build).

## Your pages

### One page per item

Map a route with a token and an items delegate. Bevel renders one page for each item.

```csharp
app.MapStatic<PostPage>("/posts/{Slug}", (ISiteData data) => data.Posts);
```

`{Slug}` is filled from the item's `Slug` property. The page receives the item through a typed parameter:

```razor
@code {
    [Parameter, EditorRequired] public BlogPost Post { get; set; } = default!;
}
```

- If a page has more than one parameter that could take the item, mark the right one with `[Model]`.
- Delegates can inject services and a `CancellationToken`, and can be async.
- Mistakes such as an unknown route token fail at the `MapStatic` call with a message that says what to fix.

More: [routing errors](docs/reference.md#routing-errors), [conventions and route groups](docs/export-and-serving.md#conventions).

### Paging

Use `MapStaticPaged` to split a list over several pages. With `mapFirstPageAtRoot: true`, page 1 lives at `/` and the rest at `/page/2`, `/page/3`:

```csharp
app.MapStaticPaged<HomePage>("/page/{PageNumber}", (ISiteData data) => data.Posts,
    pageSize: 3, mapFirstPageAtRoot: true);
```

The page receives a `BevelPagedResult<T>`, with `Items`, `PageNumber`, `TotalPages`, `PreviousPage` and `NextPage`. Link to the neighbours with `Links`:

```razor
@inject ISiteLinks Links

@foreach (var post in Page.Items) { <PostCard Post="post" /> }
@if (Page.PreviousPage is { } previous)
{
    <a rel="prev" href="@Links.To<HomePage>(new { PageNumber = previous })">Newer posts</a>
}
@if (Page.NextPage is { } next)
{
    <a rel="next" href="@Links.To<HomePage>(new { PageNumber = next })">Older posts</a>
}

@code {
    [Parameter, EditorRequired] public BevelPagedResult<BlogPost> Page { get; set; } = default!;
}
```

More: [paged mappings](docs/export-and-serving.md#paged-mappings).

### Links between pages

Routes live in `MapStatic` only. Inject `ISiteLinks` to build URLs from them:

```razor
@inject ISiteLinks Links

<a href="@Links.To(post)">Read</a>
<a href="@Links.To<PostPage>(new { Slug = "hello" })">Hello</a>
<a href="@Links.To<AboutPage>()">About</a>
```

If a link points at a page that does not exist, the export fails. Broken internal links never ship.

### RSS, sitemaps and other files

`MapStatic(pattern, handler)` takes a Minimal API handler that returns an `IResult`. Use it for XML, JSON or text:

```csharp
app.MapStatic("/rss.xml", (ISiteData data, ISiteLinks links) =>
    BevelResults.Xml(BuildRss(data, links)));
```

- `BevelResults` also has `Html`, `Json`, `Text` and `Razor`.
- Handlers may also take `HttpContext`, `HttpRequest` and `HttpResponse`. The export runs each handler with its own request (a `GET` for the route's path). Anything written directly to the response body becomes the file, and the status code and content type are taken from the response. Return nothing (or a `Task`) when you write directly.
- Bevel does not ship an RSS feed, sitemap or search index. Write them as handlers like this one.

### Route metadata

To list pages, for example in a sitemap, call `GetRoutesAsync` on `BevelEndpointRegistry`. For example, a sitemap can keep exported pages and skip the 404 page:

```csharp
app.MapStatic("/sitemap.xml", async (ISiteData data, BevelEndpointRegistry registry, IServiceProvider sp) =>
{
    var routes = await registry.GetRoutesAsync(sp);
    var pages = routes
        .Where(r => r is { IsPage: true, IsExported: true } && r.Path != "/404.html")
        .Select(r => data.Site.BaseUrl.TrimEnd('/') + r.Path);
    return BevelResults.Xml(BuildSitemap(pages));
});
```

- Each `BevelRouteInfo` has `Path`, `IsPage`, `ContentType`, `IsExported`, `PageType`, `ItemType` and `Item`. `Path` never includes the path base.
- `IsPage` is true for `MapStatic<TPage>` and `MapStaticPaged`.
- For handler routes, `ContentType` is inferred from the extension (`/rss.xml`) and may be `null`.
- Routes with `ExcludeFromStaticExport()` are included with `IsExported = false`. `GetAllRoutesAsync` still returns exported route paths only.

### Images next to posts

Put images in the post's folder and register the folder once:

```csharp
builder.AddBevel(options =>
{
    options.AssetFolders.Add(new("Data/Posts", "/posts", "*.png", "*.jpg", "*.svg", "*.webp"));
});
```

```text
Data/Posts/my-post/index.md      -> page at /posts/my-post     (the folder is the slug)
Data/Posts/my-post/diagram.svg   -> file at /posts/my-post/diagram.svg
```

- Only files matching the patterns are served and exported. At least one pattern is required, so `index.md` and `.cs` files are never published. Patterns match at any depth and ignore case.
- Source is relative to the content root. `RequestPath` starts with `/`. Neither includes `PathBase`.
- Live, Bevel serves the folder with static-file middleware in every environment, from the source folder. The export copies the same files to `<output>/posts/my-post/diagram.svg` and lists them in `.bevel-output.json`, so they are removed when you delete the source.
- An export fails if an asset's path collides with a page, another asset or a `wwwroot` file.
- Asset folders are not data. The data step ignores them.
- A page at `/posts/my-post` has no trailing slash, so a browser resolves `![x](diagram.svg)` to `/posts/diagram.svg`. Hosts that redirect to `/posts/my-post/` (GitHub Pages) make it work. Bevel's own server does not. To be safe everywhere, and under `PathBase` or `FlatHtml`, rewrite relative image URLs in your Markdown component. See [the rewrite helper](docs/export-and-serving.md#rewriting-relative-image-urls).

More: [asset folders](docs/export-and-serving.md#asset-folders).

## Building and publishing

### Exporting

An export renders every mapped page and writes plain files.

- `dotnet run -- --bevel-build` writes into `wwwroot`. Pass a directory (`--bevel-build dist`) or set `BevelOptions.OutputPath` to write elsewhere. Your `wwwroot` assets are copied alongside.
- `OutputStyle = BevelOutputStyle.DirectoryIndex` (default) writes `about/index.html`. `FlatHtml` writes `about.html`. Links follow the style.
- To export during `dotnet publish`, set `<BevelExportOnPublish>true</BevelExportOnPublish>` in your project file. That export runs as a child process with `DOTNET_gcServer=0` (an explicit `DOTNET_gcServer` in your environment wins). The published site's GC settings are not touched.
- Bevel only deletes files it wrote itself, and it refuses to overwrite a file it did not write. Custom output directories that look dangerous (your project folder, home directory, a git repo) are refused.
- Slugs must be safe as file names. Anything with `..`, separators or reserved Windows names fails the export.

More: [exporting and serving](docs/export-and-serving.md), [what Bevel will touch](docs/export-and-serving.md#what-bevel-will-touch), [deployment flow](docs/export-and-serving.md#deployment-flow).

### Development and production

You can publish a Bevel site two ways:

- **Static hosting.** Upload the exported files to GitHub Pages, Netlify, S3, Azure Static Web Apps or any web server. Bevel does not run there. The host serves the files, so configure 404 pages, fallbacks and redirects in your host's settings.
- **Your ASP.NET Core app.** Deploy the app with its exported `wwwroot`. Bevel answers its own routes, which is useful when the site lives next to live endpoints such as APIs or sign-in pages.

The rest of this section is about the second way. When the app serves the site, `BevelOptions.IsDevelopment` decides how pages are answered:

![Diagram: when an ASP.NET Core app serves the site, Development renders pages live. In other environments Bevel serves the exported file when it matches its recorded hash, and renders live with a warning when the file is missing or changed. On a static host, the host serves the files and handles fallbacks.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/serving.svg)

| Setting | In Development | In other environments |
| --- | --- | --- |
| `null` (default) | Renders live | Serves the exported file from `wwwroot` |
| `true` | Renders live | Renders live |
| `false` | Serves exported files | Serves exported files |

- Exported files are served by the Bevel endpoint itself, so authentication, CORS and output caching still run.
- Only files that match the SHA-256 in `.bevel-output.json` are served. If a file is missing or changed, the page renders live and a warning is logged.
- Routes made with `MapStatic(pattern, handler)` (RSS, sitemaps, JSON) follow the same rules. In Production the exported file is served with its recorded `Content-Type` and status, `ETag` and `304`, and your handler does not run. Your endpoint filters, authorization, CORS and output caching run first. In Development, or when the file is missing or modified, the handler runs live.
- Routes marked `.ExcludeFromStaticExport()` always run live. Plain `app.MapGet` endpoints are not Bevel routes and are never served from the export.

More: [development and production](docs/export-and-serving.md#development-and-production).

### Hosting under a sub-path

For GitHub Pages project sites (`https://you.github.io/repo/`), set `PathBase`:

```csharp
builder.AddBevel(options => options.PathBase = "/repo");
```

- `Links.To(...)` returns `/repo/posts/x/`. `Links.Asset("/css/site.css")` returns `/repo/css/site.css`. Absolute URLs are left alone.
- Exported files are not moved. The export still writes `posts/x/index.html`, not `repo/posts/x/index.html`. You upload the folder to the `/repo/` location.
- Pages render with `HttpRequest.PathBase` set to this value, so `NavigationManager` and `<base href>` see it.
- If `PathBase` is empty, live requests use the request's `PathBase`. If both exist, the option wins and nothing is prefixed twice.
- Bevel never calls `UsePathBase`. To serve live under a sub-path, call `app.UsePathBase("/repo")` yourself.
- Hand-written `href="/about"` in your markup is not rewritten. Use `Links`, or put `<base href="@Links.Asset("/")" />` in your layout.

More: [path base](docs/export-and-serving.md#path-base).

### Authorization and exported files

Conventions such as `RequireAuthorization()` apply to the live app. They cannot travel with a static file. If a mapped route requires authorization, the export stops and lists the route. Fix it with one of these:

- `.ExcludeFromStaticExport()`: not exported, still served live.
- `.AllowStaticExport()`: exported anyway, so it becomes public.
- `.AllowAnonymous()`.

More: [conventions](docs/export-and-serving.md#conventions).

### Fast rebuilds and `dotnet watch`

The data step skips itself when nothing changed, so a second `dotnet build` is quick. It runs again when any of these change:

- A file under `Data/` (`.cs`, `.md`, `.json`, anything).
- A file a data source read, including files outside `Data/`, and a file added to or removed from a wildcard folder.
- `appsettings*.json` or `bevel.json`.
- The resolved [build environment](#build-environment).

Bevel cannot see databases or APIs. If a loader reads one, run the step every time:

```xml
<PropertyGroup>
  <BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>
</PropertyGroup>
```

A rebuild (`dotnet build --no-incremental`) also forces a run. `dotnet watch` rebuilds when you edit content under `Data/`, not only code.

### Export performance

Exports render pages in parallel (`BevelOptions.ExportParallelism`, default half your cores, at most 8). The files and `.bevel-output.json` are identical for every setting.

- Each page renders in its own scope, but singletons and static state are shared. Page components and the services they call must be thread-safe. If yours are not, set `ExportParallelism = 1`.
- Exports are short-lived, so run them with workstation GC. The Web SDK defaults to server GC, which keeps gigabytes of garbage around. Set `DOTNET_gcServer=0` (or `DOTNET_GCHeapHardLimit=0x40000000` for a 1 GB cap) for `dotnet run -- --bevel-build` and in CI.

```sh
DOTNET_gcServer=0 dotnet run -c Release -- --bevel-build
```

More: [export performance](docs/export-and-serving.md#export-performance).

### See what Bevel processed

Set `LogStats` and Bevel logs one summary after the app starts, and one after each export (`--bevel-build` or `ExportStaticSiteAsync()`):

```csharp
builder.AddBevel(options => options.LogStats = true);
```

The summary lists each dataset with its kind, item count, source files, time and removed items, then route counts and what the export wrote. To read the numbers yourself, call `GetBevelStatsAsync`:

```csharp
var stats = await app.GetBevelStatsAsync();
stats.WriteTo(Console.Out); // or stats.ToString()
```

The data figures describe the last time the data step ran. Builds that find nothing changed skip the step and keep those numbers.

More: [stats, with sample output](docs/reference.md#stats).

## Reference

### Options

Set these in `builder.AddBevel(options => { ... })`.

| Option | Default | Meaning |
| --- | --- | --- |
| `IsDevelopment` | `null` | Render live (`true`), serve exported files (`false`), or follow the environment (`null`). |
| `OutputPath` | `null` | Export directory. `null` means `wwwroot`. |
| `OutputStyle` | `DirectoryIndex` | `DirectoryIndex` or `FlatHtml`. |
| `DefaultLayout` | `null` | Layout component for pages without `@layout`. |
| `PrependDoctype` | `true` | Add `<!DOCTYPE html>` when the page starts with `<html`. |
| `CopyStaticAssets` | `true` | Copy `wwwroot` assets when exporting to another directory. |
| `StaticAssetsPath` | `null` | Assets directory to copy. Defaults to `wwwroot`. |
| `CleanOutputDirectory` | `true` | Delete files a previous export wrote and this one no longer does. |
| `ExportParallelism` | `null` | Pages rendered at the same time during an export. `null` means `Math.Clamp(Environment.ProcessorCount / 2, 1, 8)`; `1` renders one at a time. Must be at least 1. Page code and services must be thread-safe. |
| `ExportOnStart` | `null` | Force export mode on or off. |
| `ExportOutputPath` | `null` | Export directory for export mode. Overrides the command line. |
| `AssetFolders` | empty | Folders of images and other files served and exported as they are: `new("Data/Posts", "/posts", "*.png")`. Patterns are required. |
| `LogStats` | `false` | Log what Bevel processed (datasets, routes, export) once at startup and once after an export. |
| `PathBase` | empty | Prefix for links when the site is hosted under a sub-path, such as `/repo`. Files are not moved. |

### MSBuild properties

Set these in your project file.

| Property | Default | Meaning |
| --- | --- | --- |
| `BevelPrebuildEnabled` | `true` | Turn the build-time data step off. |
| `BevelPrebuildAlwaysRun` | `false` | Run the data step on every build. Use it when a loader reads a database or an API. |
| `BevelDataInterfaceName` | `ISiteData` | Name of the generated data interface. |
| `BevelDataClassName` | `SiteData` | Name of the generated data class. |
| `BevelEnvironment` | `Development` for Debug, else `Production` | Environment used by build-time loaders, after `ASPNETCORE_ENVIRONMENT` and `DOTNET_ENVIRONMENT`. |
| `BevelExportOnPublish` | `false` | Export during `dotnet publish`. |
| `BevelOutputPath` | `$(PublishDir)wwwroot` (resolved at publish time, relative paths are project-relative) | Where the publish export writes. |
| `BevelImplicitUsings` | `true` | Add `using Bevel;` when `ImplicitUsings` is on. |

### Command line and environment

| What | Effect |
| --- | --- |
| `--bevel-build [dir]` or `--bevel-build=dir` | Export and exit. |
| `BEVEL_BUILD=true` | Same as `--bevel-build`. |
| `BEVEL_OUT=dir` | Export directory when `BEVEL_BUILD` is set. |

### Diagnostics

Build-time problems are reported as `file(line,col): error BEVEL0xx`. The full table is in [docs/diagnostics.md](docs/diagnostics.md). More detail on every option is in [docs/reference.md](docs/reference.md) and [docs/export-and-serving.md](docs/export-and-serving.md).

## Troubleshooting

SDK 11.0.100's Razor generator has a bug: when you build through a symlinked project path, it drops the folder from component namespaces (`Pages/Home.razor` becomes `MyApp.Home`). The symptom is `CS0234: namespace 'Pages' does not exist`. Build from the real path (`cd -P .`) or use SDK 10.

## The sample

`samples/Bevel.SampleBlog` is a small blog built with Bevel. It uses most of the features above:

- YAML for site settings, JSON for authors (unique ids and handles), XML for navigation (an enum for header and footer links), and Markdown posts.
- A `Markdown` component that renders `RawMarkdown` with Markdig.
- Processors that compute the excerpt (`FirstParagraph`, a member processor), word count and reading time (`PostStats`) at build time.
- Posts in nested folders (`why-razor-components-shine/index.md`) that may list `contributors`, a list `[Reference]`.
- A C# loader that reads a CSV of .NET releases with CsvHelper into a table page at `/releases`, and registers the file so incremental builds track it.
- A paged home page. Tags, categories and months link through `Links.To(group)`.
- A sitemap built from route metadata.
- C# loaders for metrics, an RSS feed, a search index and a live `/api/search` endpoint.

![Screenshot: the sample blog's home page with a site header and navigation, a hero, and the first page of a paged list of post cards showing date, reading time, author, category and tags.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/sample-home.png)

The home page: header navigation, a hero, and page 1 of 2 of the paged post list (date, reading time, author, category and tags on each card, with an "Older posts" link).

![Screenshot: a sample blog post page with date, reading time, word count, category and byline, an On this page table of contents, and Markdown rendered by the site's own component, including a table.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/sample-post.png)

A post page: date, reading time and word count computed at build time by a processor, category, byline, an "On this page" table of contents built from the Markdown headings, and the body rendered by the site's own Markdown component, including a table.

Its third-party icons and fonts are credited in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

```sh
dotnet run --project samples/Bevel.SampleBlog                        # live
dotnet run --project samples/Bevel.SampleBlog -- --bevel-build      # writes samples/Bevel.SampleBlog/wwwroot
```

## Contributing

```sh
dotnet build Bevel.slnx
dotnet test Bevel.slnx
./eng/smoke-test.sh      # packs Bevel and installs it into a fresh app
```

Source is in `src/Bevel` (runtime and MSBuild targets) and `src/Bevel.Prebuild` (the build-time data step). Tests are in `tests/Bevel.Tests`.

## Releasing

See [RELEASING.md](RELEASING.md).

## License

MIT. See [LICENSE](LICENSE).
