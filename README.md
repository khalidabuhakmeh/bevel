# Strop

Strop adds static pages to an ASP.NET Core app. Your pages are Razor components (`.razor`). Your content lives in files under `Data/` (Markdown, JSON, YAML, XML, or C# loaders). Strop reads those files at build time and turns them into typed C# data.

While you develop, the app renders pages live. When you are ready, one command writes plain HTML files you can host anywhere.

## Requirements

- The .NET 10 SDK.
- An ASP.NET Core project that uses the Web SDK (`Microsoft.NET.Sdk.Web`).

**Pin the SDK with a `global.json`.** In a fresh `dotnet new web` app on SDK 11, the Razor generator produced no component types, so pages did not compile. Until that is sorted out, put a `global.json` next to your project that selects SDK 10 (shown in the walkthrough below). CI and the smoke test do the same.

## Install

```sh
dotnet add package Strop --prerelease
```

Drop `--prerelease` once 1.0 ships.

## Your first static page

This walkthrough starts from nothing and ends with `wwwroot/index.html`. Replace `MySite` with your own project name wherever it appears in a namespace.

**1. Create an app and pin the SDK.**

```sh
mkdir MySite && cd MySite
dotnet new globaljson --sdk-version 10.0.100 --roll-forward latestFeature
dotnet new web -n MySite -f net10.0 -o .
dotnet add package Strop --prerelease
```

**2. Add some data.** Strop loads anything under `Data/` at build time. Create `Data/Site/site.json`:

```json
{ "title": "My Site" }
```

Next to it, create `Data/Site/SiteInfo.cs`. The attribute names the dataset (`Site`) and points at the file, relative to this `.cs` file:

```csharp
namespace MySite.Data.Site;

[StropDataSource("Site", "./site.json")]
public sealed record SiteInfo(string Title);
```

When you build, Strop generates an `ISiteData` interface with a `Site` property of type `SiteInfo`.

**3. Add the page.** Create `_Imports.razor` in the project root:

```razor
@using Microsoft.AspNetCore.Components.Web
@using Strop
```

Then `Pages/HomePage.razor`:

```razor
@inject ISiteData Data
<html>
<head><title>@Data.Site.Title</title></head>
<body><h1>@Data.Site.Title</h1></body>
</html>
```

**4. Map it.** Replace `Program.cs`:

```csharp
using MySite.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.AddStrop();

var app = builder.Build();
app.MapStatic<HomePage>("/");
app.Run();
```

**5. Run it.**

```sh
dotnet run
```

Open the URL it prints. In the Development environment the page renders live, so edit `HomePage.razor` or `site.json`, rebuild (or use `dotnet watch`), and refresh.

**6. Export it.**

```sh
dotnet run -- --strop-build
```

This renders every mapped page and writes `wwwroot/index.html`. The app binds no port and exits when it is done. Copy `wwwroot` to any static host.

Strop also writes `wwwroot/.strop-output.json`, a manifest of what it wrote. You can ignore it or leave it out of your upload.

## Next steps

### One page per item

Map a route with a token and an items delegate. Strop renders one page for each item.

```csharp
app.MapStatic<PostPage>("/posts/{Slug}", (ISiteData data) => data.Posts);
```

`{Slug}` is filled from the item's `Slug` property. The page receives the item through a typed parameter:

```razor
@code {
    [Parameter, EditorRequired] public BlogPost Post { get; set; } = default!;
}
```

If a page has more than one parameter that could take the item, mark the right one with `[StropModel]`. Delegates can inject services and a `CancellationToken`, and can be async. Mistakes such as an unknown route token fail at the `MapStatic` call with a message that says what to fix.

For paging, use `MapStaticPaged<TPage>("/page/{PageNumber}", items, pageSize: 10)`. The page receives a `StropPagedResult<T>`.

### Markdown posts

Put `.md` files in a folder with a record that matches the front matter:

```csharp
[StropDataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug, string Title, DateOnly Date, string Summary,
    string Html, string Excerpt, int WordCount, int ReadingMinutes);
```

```markdown
---
title: Hello
date: 2026-01-05
summary: My first post.
---
Body text in **Markdown**.
```

Strop fills `Slug`, `Html`, `Excerpt`, `WordCount`, `ReadingMinutes`, `Headings`, `SourcePath` and `RawMarkdown` for you. A file with `draft: true` is skipped unless you set `IncludeDrafts = true`. Output the body with `@((MarkupString)Post.Html)`.

Use `./x.json`, `./x.yaml`, `./x.xml` the same way. A JSON or YAML array becomes `IReadOnlyList<T>`; an object becomes `T`. Paths starting with `./` or `../` are relative to the `.cs` file that holds the attribute.

### References between datasets

`[StropReference]` links a member to an item in another dataset by key:

```csharp
public sealed record BlogPost(
    string Slug, string Title,
    [StropReference("Authors")] Author Author);
```

With `authorId: ada` in the front matter, `post.Author` is the same `Author` instance that is in `Data.Authors`. A missing or unknown key fails the build. Strop orders datasets by their dependencies for you.

### Group items (tags, categories)

Put a grouping attribute on a property and Strop builds a dataset of groups from it:

```csharp
[StropDataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug, string Title,
    [GroupBy("Tags")] string[] Tags,
    [GroupBy("Categories")] string Category,
    [GroupByDate("Archive", GroupPeriod.Month)] DateOnly Date,
    [GroupByFlag("Highlights", "Featured", "More posts")] bool Featured);
```

Groups hang off the dataset they come from, so the call site says where the data comes from:

```csharp
app.MapStatic<TagPage>("/tags/{Slug}", (ISiteData data) => data.Posts.Tags);
app.MapStatic<CategoryPage>("/categories/{Slug}", (ISiteData data) => data.Posts.Categories);
```

Each group has `Text`, `Slug`, `Count`, `Keys` and `Items`. `Items` are the same instances as `data.Posts`. Strop generates the group types for you, nested in a static class named after the item type, so a page takes `BlogPostGroups.Tag`:

```razor
@code {
    [Parameter, EditorRequired] public BlogPostGroups.Tag Tag { get; set; } = default!;
}
```

`data.Posts` is still a list of posts. It is a generated `PostsCollection` that also has the group properties.

Pick the attribute that matches the property. `[GroupBy]` takes text (a `string` or a list of strings), `[GroupByDate]` takes dates, `[GroupByFlag]` takes a `bool`. For anything else, write a grouper:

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

Groupers are created from your build-time services, so they can take dependencies. Their types must live under `Data/`. See the [reference](docs/reference.md#groups) for every option.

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
    StropResults.Xml(BuildRss(data, links)));
```

`StropResults` also has `Html`, `Json`, `Text` and `Razor`. See the sample for a working RSS feed, sitemap and search index.

### Development and production

`StropOptions.IsDevelopment` decides how pages are answered:

| Setting | In Development | In other environments |
| --- | --- | --- |
| `null` (default) | Renders live | Serves the exported file from `wwwroot` |
| `true` | Renders live | Renders live |
| `false` | Serves exported files | Serves exported files |

Exported files are served by the Strop endpoint itself, so authentication, CORS and output caching still run. Only files that match the SHA-256 in `.strop-output.json` are served. If a file is missing or changed, the page renders live and a warning is logged.

Routes made with `MapStatic(pattern, handler)` always run your handler.

### Exporting and deploying

- `dotnet run -- --strop-build` writes into `wwwroot`. Pass a directory (`--strop-build dist`) or set `StropOptions.OutputPath` to write elsewhere. Your `wwwroot` assets are copied alongside.
- `OutputStyle = StropOutputStyle.DirectoryIndex` (default) writes `about/index.html`. `FlatHtml` writes `about.html`. Links follow the style.
- To export during `dotnet publish`, set `<StropExportOnPublish>true</StropExportOnPublish>` in your project file.
- Strop only deletes files it wrote itself, and it refuses to overwrite a file it did not write. Custom output directories that look dangerous (your project folder, home directory, a git repo) are refused.
- Slugs must be safe as file names. Anything with `..`, separators or reserved Windows names fails the export.

The details are in [docs/export-and-serving.md](docs/export-and-serving.md).

### Build-time services

Loaders can take constructor dependencies. Write a `Data/DataStartup.cs` that implements `IStropDataStartup`, register your services there, and call the same method from `Program.cs`:

```csharp
public sealed class DataStartup : IStropDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        => services.AddBlogServices(configuration);
}
```

Write an `IStropDataLoader<T>` when you need to combine datasets, compute values or call a database. Use `[StropDependsOn("Posts")]` to run after another dataset. The build needs access to whatever the loaders use, and loader output is embedded in generated code, so never put secrets into a dataset.

### Authorization and exported files

Conventions such as `RequireAuthorization()` apply to the live app. They cannot travel with a static file. If a mapped route requires authorization, the export stops and lists the route. Fix it with `.ExcludeFromStaticExport()` (not exported, still served live), `.AllowStaticExport()` (exported anyway, so it becomes public) or `.AllowAnonymous()`.

## Reference

### Options

Set these in `builder.AddStrop(options => { ... })`.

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
| `ExportOnStart` | `null` | Force export mode on or off. |
| `ExportOutputPath` | `null` | Export directory for export mode. Overrides the command line. |

### MSBuild properties

| Property | Default | Meaning |
| --- | --- | --- |
| `StropPrebuildEnabled` | `true` | Turn the build-time data step off. |
| `StropDataInterfaceName` | `ISiteData` | Name of the generated data interface. |
| `StropDataClassName` | `SiteData` | Name of the generated data class. |
| `StropEnvironment` | `Development` for Debug, else `Production` | Environment used by build-time loaders, after `ASPNETCORE_ENVIRONMENT` and `DOTNET_ENVIRONMENT`. |
| `StropExportOnPublish` | `false` | Export during `dotnet publish`. |
| `StropOutputPath` | `$(PublishDir)wwwroot` (resolved at publish time, relative paths are project-relative) | Where the publish export writes. |
| `StropImplicitUsings` | `true` | Add `using Strop;` when `ImplicitUsings` is on. |

### Command line and environment

| What | Effect |
| --- | --- |
| `--strop-build [dir]` or `--strop-build=dir` | Export and exit. |
| `STROP_BUILD=true` | Same as `--strop-build`. |
| `STROP_OUT=dir` | Export directory when `STROP_BUILD` is set. |

### Diagnostics

Build-time problems are reported as `file(line,col): error STROP0xx`. The full table is in [docs/diagnostics.md](docs/diagnostics.md). More detail on every option is in [docs/reference.md](docs/reference.md).

## The sample

`samples/Strop.SampleBlog` is a small blog. It uses YAML for site settings, JSON for authors, XML for navigation, Markdown posts, C# loaders for tags and metrics, an RSS feed, a sitemap, a search index and a live `/api/search` endpoint. Its third-party icons and fonts are credited in `THIRD-PARTY-NOTICES.md`.

```sh
dotnet run --project samples/Strop.SampleBlog                        # live
dotnet run --project samples/Strop.SampleBlog -- --strop-build      # writes samples/Strop.SampleBlog/wwwroot
```

## Contributing

```sh
dotnet build Strop.slnx
dotnet test Strop.slnx
./eng/smoke-test.sh      # packs Strop and installs it into a fresh app
```

Source is in `src/Strop` (runtime and MSBuild targets) and `src/Strop.Prebuild` (the build-time data step). Tests are in `tests/Strop.Tests`.

## Releasing

See [RELEASING.md](RELEASING.md).

## License

MIT. See [LICENSE](LICENSE).
