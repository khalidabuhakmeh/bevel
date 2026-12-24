---
title: Troubleshooting
description: Fix Bevel build errors, export failures, broken links under a sub-path, and missing or stale pages.
order: 1
since: "0.1"
---

Find your symptom below. Each entry names the cause and the fix. For a specific error code, look it up in the diagnostics reference first.


```bash title="Terminal"
dotnet build -c Release 2>&1 | grep -E "error|warning"
```

Most problems show up as `file(line,col): error BEVEL0xx` in the build. Bevel lists every data problem in one run, and each message ends with a `Help:` link. Look the code up in <xref:reference/diagnostics>. This page covers the problems that have no code.

## The build

Start here when `dotnet build` fails or your data looks wrong. Find the message that matches yours.

### I get `CS0234: namespace 'Pages' does not exist`

SDK 11.0.100's Razor generator has a bug. When you build through a symlinked project path, it drops the folder from component namespaces, so `Pages/Home.razor` becomes `MyApp.Home`.

Build from the real path, or use SDK 10.

```bash title="Terminal"
cd -P .
dotnet build
```

### My `ISiteData` is missing or has no `Posts`

Check these, in order. Bevel only runs when a `Data` folder or `bevel.json` exists, and the dataset name is the property name.

```text title="Layout"
MySite/
├── MySite.csproj
└── Data/
    ├── Post.cs
    └── Posts/
        └── hello.md
```

```csharp title="Data/Post.cs" nocompile
using Bevel;

[DataSource("Posts", "./**/*.md")]
public sealed record Post(string Title, string RawMarkdown);
```

```bash title="Terminal"
dotnet build 2>&1 | grep BEVEL
```

Then make sure <xref:MSBuild.BevelPrebuildEnabled> is not `false` in your project, and read the build output for `BEVEL` errors above the first C# error.

### My edit to a file did not change the output

In Development, Bevel watches `Data/`, `bevel.json`, `wwwroot/`, asset folders, and minified CSS and pushes updates
over `/_bevel/live`. Check these first:

- **A banner appears in the dev toolbar.** Fix the reported `BEVELnnn` error in your data file and save again.
- **`DevTools.LiveReload` is disabled.** Re-enable it, or restart with `dotnet watch --no-hot-reload`.
- **A custom singleton service caches `ISiteData`.** Register it as Scoped, or invalidate it with
  `IBevelDataChangeNotifier`. See <xref:get-started/local-development>.
- **You edited `Data/**/*.cs` schema code.** Rebuild and restart via `dotnet watch --no-hot-reload`:

```bash title="Terminal"
dotnet watch --no-hot-reload
```

The prebuild skips itself when no input changed. It tracks everything under `Data/`, files a data source read, `appsettings*.json` and `bevel.json`. If a loader reads a database, an API or a file it did not register, force the run:

```xml title="MySite.csproj"
<PropertyGroup>
  <BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>
</PropertyGroup>
```

See <xref:MSBuild.BevelPrebuildAlwaysRun>. `dotnet build --no-incremental` also forces a run once:

```bash title="Terminal"
dotnet build --no-incremental
```

### My processor or grouper is not found

The build-time tool compiles only `Data/**/*.cs`. A processor, grouper or loader declared in another project folder fails with [[BEVEL074]]. Move it under `Data/` or into a package the project references.

A type that uses the generated `ISiteData` cannot live there either, because the prebuild has not made it yet. Put those classes outside `Data/`.

### A `Bevel.Markdown` processor gives BEVEL074

The prebuild compiles `Data/**/*.cs` on its own and does not read the `using` lines in `_Imports.razor`. Add the `using` to each `Data/` file that uses `ExcerptProcessor` and the others. The error text names the namespace to import when the type exists in a referenced package.

### BEVELMD001 or BEVELMD002

`AddBevelMarkdown` is missing from the build-time services ([[BEVELMD001]]) or the app's services ([[BEVELMD002]]). They are separate containers, so call it in both places.

```csharp title="Data/DataStartup.cs" nocompile
using Bevel.Markdown;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelMarkdown();
}
```

```csharp title="Program.cs" nocompile
builder.Services.AddBevelMarkdown();
```

See <xref:extensions/bevel-markdown>.

### A service is missing in a processor

A processor is built from the build-time service container, not your app's. Register the service in an `IBevelDataStartup` class:

```csharp title="Data/DataStartup.cs" nocompile
public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddSingleton<IMyService, MyService>();
}
```

The errors are [[BEVEL043]], [[BEVEL044]] and [[BEVEL086]].

## The export

These problems show up when you run the export or when the exported files aren't what you expected.

### The export refuses to run

Bevel stops before it writes anything when it finds a route that needs authorization: static files cannot enforce it. Serve the route live only, or allow it into the export if you really want it public:

```csharp title="Program.cs" nocompile
app.MapGet("/admin", () => "members only")
    .RequireAuthorization()
    .ExcludeFromStaticExport(); // or .AllowStaticExport()
```

It also refuses an unsafe output folder: a filesystem root, your home folder, your project folder, a symbolic link, or any folder with a `.csproj`, `.sln`, or `.git` entry. Use a folder such as `dist` or the default `wwwroot`.

### I get "No page '/posts/nope' exists"

A link points at a route no `MapStatic` creates. Fix the value you pass to `Links.To`, or add the mapping. Bevel lists the known routes in the message.

```csharp title="Program.cs" nocompile
app.MapStatic<PostPage>(
    "/posts/{Slug}",
    (ISiteData data) => data.Posts);
```

### I get "no mapping renders the type" or "two mappings render the type"

`Links.To<TPage>(item)` needs exactly one mapping for a page type. Add the `MapStatic`, or drop the duplicate when two mappings render the same page.

```csharp title="Program.cs" nocompile
// one mapping per page type
app.MapStatic<PostPage>(
    "/posts/{Slug}",
    (ISiteData data) => data.Posts);
```

### Drafts showed up in my export

You exported from a Debug build. Debug builds run build-time code as `Development`, so a processor that keeps drafts there keeps them. Bevel logs a warning when it exports data built for `Development`. Export in Release, or force Production:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
# or
ASPNETCORE_ENVIRONMENT=Production dotnet run -- --bevel-build
```

### Two pages write to one file

Bevel checks every output path before the first page renders. A duplicate path, an asset folder that collides with a page, or a `wwwroot` file with the same path as a route fails the export. Rename one of them. The error lists both sources.

### An export step failed

A step you added with `AfterExport` or `AddBevelExportStep` threw. The files are already written. Bevel wraps the error and names the step, and `--bevel-build` exits with code 1. Fix the step, then export again.

## Links and files

Use these when links, paths or images work in development but break in the exported site.

### My links break under a sub-path

You host at `https://you.github.io/repo/`, but links point at `/`. Set the path base and build links with `Links.To(...)` and `Links.Asset(...)`. For HTML you cannot change, such as Markdown rendered to a `MarkupString`, also turn on link rewriting.

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.PathBase = "/repo";
    options.RewriteHtmlLinks = true;
});
```

```razor title="Components/Pages/PostPage.razor" nocompile
<a href="@Links.Route("/about")">About</a>
<img src="@Links.Asset("/img/logo.svg")" alt="Logo" />
```

See <xref:BevelOptions.PathBase> and <xref:BevelOptions.RewriteHtmlLinks>.

### My page 404s with a trailing slash

With `FlatHtml`, the host has `about.html`, not `about/index.html`. Static hosts such as GitHub Pages answer `/about/` with a 404 and `/about` with a 200. Link without a slash, which is the default for `FlatHtml`, and check what your host does in <xref:deploy/other-hosts#trailing-slashes>.

If you use `DirectoryIndex` and one form works while the other redirects or fails, set <xref:BevelOptions.TrailingSlash> to match the host. `Always` is for `DirectoryIndex` only, and fails at startup with [[BEVEL137]] with `FlatHtml`.

### A relative image in a post is broken

By default, Bevel pages have no trailing slash (`/posts/my-post`), so `how-it-works.svg` resolves to `/posts/how-it-works.svg`. Prefix relative image URLs with the post's asset folder:

```razor title="Components/Pages/PostPage.razor" nocompile
<img src="@Links.Asset($"/posts/{Post.Slug}/how-it-works.svg")"
     alt="How it works" />
```

The sample blog's `Markdown` component does this with an `AssetBase` parameter. See <xref:recipes/blog>.

Setting <xref:BevelOptions.TrailingSlash> :since[0.11] to `Always` makes the page URL `/posts/my-post/`, where relative URLs resolve inside the folder. A fixed link shape makes this predictable, but the prefix above still works everywhere.

### My page renders live, with a warning, in production

Bevel serves an exported file only when `.bevel-output.json` lists it, and its SHA-256 still matches. If you changed a file by hand, copied files over the export, or the manifest is missing, the page renders live, and Bevel logs a warning once for that route. Re-export instead of editing files.

## Structured data

<Since Version="0.7" />

For missing JSON-LD, duplicate scripts or [[BEVEL118]] to [[BEVEL124]], see <xref:extensions/bevel-structureddata/troubleshooting>.

## Dev tools

<Since Version="0.7" />

For a missing toolbar, a `404` from `/_bevel/api/v1`, a failed panel ([[BEVEL129]]) or `AllowRemote` ([[BEVEL128]]), see <xref:help/dev-tools#troubleshooting>.

## Still stuck?

Turn on `LogStats` to see what Bevel built, then open an issue with the output. See <xref:help/what-bevel-processed>.

## Related

- <xref:reference/diagnostics>
- <xref:help/faq>
- <xref:help/dev-tools>
- <xref:reference/cli-and-environment>
