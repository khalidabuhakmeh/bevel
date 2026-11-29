# Reference

More detail on the pieces the README only sketches.

## Declaring datasets

```csharp
[DataSource("Site", "./site.yaml", LoadOrder = 1)]
public sealed record SiteConfig(string Title, string Description);

[DataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);

[DataSource("Navigation", "./navigation.xml", Element = "link")]
public sealed record NavItem(string Label = "", string Href = "/", string Location = "header");
```

The extension picks the format: `.json`, `.yaml`/`.yml`, `.xml`, `.md`/`.markdown`. A directory means Markdown documents. A root array gives `IReadOnlyList<T>`. A root object gives `T`. XML elements bind constructor parameters by attribute or child-element name, ignoring case.

### Paths

- `./x` and `../x` resolve relative to the `.cs` file that declares the attribute.
- Anything else is relative to the project root, or absolute.
- The last segment may be a wildcard (`./*.md`). It matches files in that directory only, sorted by path. No matches gives an empty list. A missing directory is an error.
- A bare `**` segment matches folders at any depth: `./**/*.md`. The part before the first wildcard is the root. Files are sorted by their path relative to the root (ordinal, `/` separators). Other wildcards are only allowed in the last segment.
- Recursive (`**`) enumeration skips hidden and system entries silently. Symbolic links and other reparse points (files and directories) are never followed. Each is skipped with a build message: `Dataset 'Posts': skipped symbolic link 'content/shared' (symlinks are not followed).`
- `SourcePath` is the path relative to the wildcard root, with `/` separators: `guides/intro/index.md`. For `./*.md` it is the file name.

```text
Data/
  Site/        SiteConfig.cs   site.yaml
  Authors/     Author.cs       authors.json
  Navigation/  NavItem.cs      navigation.xml
  Posts/       BlogPost.cs     getting-started.md
```

## Markdown binding

Bevel reads Markdown as front matter plus the raw body. It does not render it. `T` binds from the front matter plus:

- `Slug`: the file name without extension. For `index.md` or `index.markdown` below the wildcard root, the name of the containing folder. `slug:` in the front matter wins.
- `SourcePath`: see [Paths](#paths).
- `RawMarkdown`: the body, with the front matter removed.

Matching ignores case. Document fields win, except `Slug`.

- The front matter is delimited by `---` lines (trailing spaces or tabs allowed). The closing line may be the last line without a newline.
- `RawMarkdown` and the front matter are always normalized to LF, whatever the file uses, so output is identical on every OS.
- `Slug` from the file name, folder name or `slug:` is Unicode-normalized to NFC. It is not lowercased. Use `[Unique(IgnoreCase = true)]` to catch case collisions.

### Required and optional values

Every dataset format (JSON, YAML, XML, Markdown) is strict. A missing value is a build error (`BEVEL092`) unless the member is optional:

- Optional: a constructor parameter with a default value, a nullable member (`string?`, `int?`), and members Bevel fills (`Slug`, `SourcePath`, `RawMarkdown` for Markdown), `[Reference]` members (they have their own `Required` setting) and `[Process]` members.
- Required: any other constructor parameter, and `required` properties. A `null` for a non-nullable member counts as missing.
- When the item type has a record-level `[Process]`, the check before processing is skipped, since the processor completes the item. After all processors ran, any non-nullable reference-type member (`string`, arrays, lists, classes) that is still `null` fails with `BEVEL092`. `[Reference]` members are exempt. Value types are not checked after processing, since a default cannot be told from a value.

Render `RawMarkdown` in a component with your own Markdig setup (see the README). Core has no Markdown pipeline and no Markdig dependency.

A record that declares `Html`, `Excerpt`, `WordCount`, `ReadingMinutes` or `Headings` fails with `BEVEL080`, unless the front matter supplies the key, the member has a member-level `[Process]`, or the type has a record-level `[Process]`.

`draft` is ordinary front matter, with no special handling (see [Processors](#processors) for dropping drafts). Front matter keys that match no member are ignored. `OrderBy = "Date desc, Title"` sorts any list dataset. An unknown member fails the build.

Bevel does not check slugs by itself. Add `[Unique]` (see below).

### Unique values

`[Unique]` (constructor parameter or property) requires a member's value to be unique across a list dataset. It works on any `[DataSource]` list: Markdown, JSON, YAML and XML. Datasets from C# loaders are not checked.

```csharp
public sealed record Post([Unique(IgnoreCase = true)] string Slug, [Unique] string Title, ...);
```

- `IgnoreCase` (default `false`). Strings compare with `Ordinal`, or `OrdinalIgnoreCase` when true. Other types use their default equality. `IgnoreCase = true` on a non-string member fails with `BEVEL091`.
- Several members can be `[Unique]`. Each is checked on its own.
- The check runs after processors and `OrderBy`, on the final values. `null` values are skipped.
- A duplicate fails with `BEVEL079`: `Dataset 'Posts': 'Slug' value 'intro' is used by 'a.md' and 'guides/intro/index.md'.` The item names are the `SourcePath` when the record has one, else `item #n`.
- Without `IgnoreCase`, two strings that differ only by case give the warning `BEVEL089` (a real MSBuild warning at the attribute, so `WarningsAsErrors` works).
- `[Unique]` on a single-object dataset fails with `BEVEL090`.
- Declare it in one place like the other member attributes (`BEVEL078`).

## Processors

A processor computes a member at build time. Core ships none.

```csharp
public interface IProcessor<in TSource, TResult> { TResult Process(TSource source); }
public interface IProcessor<TItem> { ProcessResult<TItem> Process(TItem item); }
```

| Form | Declared as | Implements |
| --- | --- | --- |
| Member | `[Process<T>(nameof(Source))]` on a property or constructor parameter | `IProcessor<TSource, TResult>` |
| Record | `[Process<T>]` on the item type, optional `Order` (lower first), repeatable | `IProcessor<TItem>` where `TItem` is the item type |

A record processor returns a `ProcessResult<TItem>`: the item (usually from a `with` expression, so it can set several members, including `init` ones), or `ProcessResult.Remove`. `TItem` and `ProcessResult.Remove` (a `RemoveMarker`) both convert implicitly, so `=> post.Draft ? ProcessResult.Remove : post;` compiles. `IsRemoved` tells the two apart; `Item` throws when the item was removed.

- Removing an item ends its pipeline: later record processors do not run for it. It is absent from the data, groups and `[Unique]` checks.
- A `[Reference]` to a removed item fails: `... has no item with Slug 'my-draft': key 'my-draft' was removed by processor 'DropDrafts'.`
- Removing in a single-object dataset fails with `BEVEL093`. Member processors cannot remove.
- A result that holds `null` is `BEVEL085`, like returning `null`.

- Works for JSON, YAML, XML and Markdown datasets, lists and single objects.
- Order: bind, member processors, record processors (by `Order`, then the order written), then `OrderBy`, `[Unique]`, `[Reference]` targets of later datasets, groups, and loaders that depend on the dataset.
- A processed value replaces the file or front matter value. There is no error.
- A processor is created with the build-time service container, so it can take dependencies. Its type must be under `Data/`. `IDisposable` and `IAsyncDisposable` processors are disposed after the dataset loads.
- Synchronous only. No chaining: a source member cannot itself be processed, and cannot be the member itself. A member cannot have both `[Reference]` and `[Process]`.
- Output is embedded in generated code. Processors run at build time, so there is no `ISiteLinks`.

See `BEVEL080` to `BEVEL088` in [diagnostics](diagnostics.md).

## References

`[Reference("Dataset")]` resolves a member from another dataset. It works on Markdown, JSON and YAML datasets, and the target becomes a dependency automatically.

- `From`: the source key. Defaults to `{member}Id`, then `{member}`.
- `Key`: the key in the target. Defaults to `Id`, matched as a string without regard to case. `1` matches `"1"`.
- `Required`: defaults to `true`. Empty keys, unknown ids and duplicate keys fail the build.

Lists (`Author[]`, `IReadOnlyList<Author>`) resolve from a list of keys. The snapshot stores keys only, so `post.Author` is the same instance as the item in `Data.Authors`.

A dataset cannot reference itself (`[Reference("Posts")]` on a `Posts` item type): items would have to exist before they are built. The build fails with `BEVEL094`. Store the keys and look the items up when the page renders:

```csharp
[DataSource("Posts", "Data/Posts")]
public sealed record BlogPost(
    [property: Unique] string Slug, string Title, string[]? RelatedSlugs = null);
```

```razor
@foreach (var related in Data.Posts.Where(p => post.RelatedSlugs?.Contains(p.Slug) == true))
{
    <a href="@Links.To(related)">@related.Title</a>
}
```

## Groups

See the [changelog](../CHANGELOG.md) for what changed from the first version of this feature: renamed attributes, the `<Dataset>Collection` type and `Posts.Tags` dataset names.

A grouping attribute on a constructor parameter or property of a dataset's item type turns that property into a dataset of groups. A member declares its grouping attribute in one place: on the property, or on constructor parameters. A positional record declares it on the parameter. If a member has the attribute on both, or on several constructors with different options, the build fails with `BEVEL076`. The same attribute repeated identically on several constructors counts once. `[Reference]` follows the same rule (`BEVEL078`).

| Attribute | Property types | Value | Default `OrderBy` |
| --- | --- | --- | --- |
| `[GroupBy("Tags")]` | `string`, `string?`, `string[]`, `IReadOnlyList<string>`, `IEnumerable<string>`, `List<string>` | `string` (the text) | `Count desc, Text` |
| `[GroupByDate("Archive", GroupPeriod.Month)]` | `DateOnly`, `DateTime`, `DateTimeOffset`, and nullable forms | `DateOnly`, the first day of the period | `Value desc` |
| `[GroupByFlag("Highlights", "Featured", "More posts")]` | `bool`, `bool?` | `bool` | `Value desc` |
| `[GroupBy<TGrouper>("ReadingTimes")]` | whatever `TGrouper` accepts | the grouper's `TGroupValue` | `Value` if it is `IComparable`, else `Count desc, Text` |

Numbers, enums and other types need a custom grouper. A property of the wrong type for its attribute fails the build and names the attribute to use.

Options shared by all four: `TypeName`, `Key`, `Source` and `OrderBy`.

- `TypeName`: the generated type name. Defaults to the singular of the name (`Tags` becomes `Tag`, `Categories` becomes `Category`, `Archive` stays `Archive`).
- `Key`: the member that identifies an item. Defaults to `Slug`, then `Id`. Keys must be unique in the parent, ignoring case.
- `Source`: the parent dataset. Only needed when the item type belongs to several datasets.
- `OrderBy`: `Text`, `Slug`, `Value` and `Count`, each with an optional `asc` or `desc`.

Text groups trim values, skip empty ones, and merge values that have the same slug. `Text` is the first spelling Bevel finds. Spellings that differ only in case or spacing merge silently. Spellings that differ in other ways but still share a slug (`Node.js` and `Node js`) merge too, with warning `BEVEL077` that lists them. `[GroupByDate]` has a required `GroupPeriod` (`Year`, `Month` or `Day`) and an optional `Format`. Slugs are `2026`, `2026-11` and `2026-11-25`. Default text is `2026`, `November 2026` and `November 25, 2026`, in the invariant culture. `Format` is a .NET date format applied to `Value` and changes only the text. `DateTime` and `DateTimeOffset` use the date as written, with no time-zone conversion. `[GroupByFlag]` takes the text for `true` and `false` (`Yes` and `No` by default). Null values are skipped.

### What gets generated

For a `BlogPost` dataset named `Posts` with `Tags` and `Categories` groups:

```csharp
public static partial class BlogPostGroups
{
    public sealed partial record Tag : Group<BlogPost, string>;
    public sealed partial record Category : Group<BlogPost, string>;
}

public sealed partial class PostsCollection : IReadOnlyList<BlogPost>
{
    public IReadOnlyList<BlogPostGroups.Tag> Tags { get; }
    public IReadOnlyList<BlogPostGroups.Category> Categories { get; }
}

public partial interface ISiteData
{
    PostsCollection Posts { get; }
}
```

`Group<TItem>` has `Text`, `Slug`, `Keys`, `Items` and `Count`. `Group<TItem, TValue>` adds a typed `Value`. The snapshot stores keys and values only. `Items` are linked to the instances in the parent list when the group is first used. Each group is read on first access.

The graph names a group dataset `Posts.Tags`. A loader that needs it declares `[DependsOn("Posts.Tags")]` and reads `context.Get<IReadOnlyList<Group<BlogPost>>>("Posts.Tags")`.

### Slugs

`BevelSlug.Slugify` keeps letters and digits, removes accents and turns every other run of characters into one dash. It also spells out three symbols so common names stay distinct: `#` becomes `sharp`, `+` becomes `plus` and `&` becomes `and`. `C#` is `c-sharp`, `C++` is `c-plus-plus` and `R&D` is `r-and-d`. `ASP.NET Core` is still `asp-net-core`. Text that has no letters or digits becomes `item`.

**Compatibility.** Before this change, `#`, `+` and `&` were treated like any other punctuation, so `C#` produced `c` and `C++` produced `c`. They now produce `c-sharp` and `c-plus-plus`. Any slug you compute with `BevelSlug.Slugify` can change if the input has one of these symbols. That covers group slugs and the links or paths your own code builds with it, so existing URLs may move. Update the links, or keep the old URLs working with a redirect:

```csharp
app.MapGet("/tags/c", () => Results.Redirect("/tags/c-sharp", permanent: true));
```

Redirects can also live in your host or CDN. Slugs of Markdown files are not affected. They come from the file name.

### Custom groupers

```csharp
public interface IGrouper<in TValue, TGroupValue>
{
    IEnumerable<GroupKey<TGroupValue>> GetGroups(TValue value);
}

public readonly record struct GroupKey<TGroupValue>(TGroupValue Value, string Text, string? Slug = null);
```

`GetGroups` returns zero keys to leave a value ungrouped, or several to put it in several groups. For a collection property, it runs once per element. Null values are never passed in. `Slug` defaults to the slug of `Text`. Keys with the same slug merge, and the first `Text` and `Value` win. Two different values with one slug, or an empty `Text`, fail the build. A grouper that implements `IDisposable` or `IAsyncDisposable` is disposed after grouping, even when grouping fails.

Bevel creates one grouper per attribute with the build-time service container, so constructor dependencies come from your `IBevelDataStartup`. The type must be declared under `Data/`.

### Names

Group names are properties of the parent collection. They must be unique within the parent and cannot be `Count`, `Item`, `GetEnumerator` or an `object` member name. The names `<Item>Groups` and `<Dataset>Collection` are namespace-level and are checked against `ISiteData`, `SiteData` and your own types.

## Asset folders

`BevelOptions.AssetFolders` is an `IList<BevelAssetFolder>`. `BevelAssetFolder(string Source, string RequestPath, params string[] Patterns)`: `Source` is relative to the content root (or absolute), `RequestPath` starts with `/`, and `Patterns` are file globs matched at any depth (a pattern without `/` gets `**/`), case-insensitively. At least one pattern is required; there is no default. Only matching files are served (live, `404` otherwise) and copied on export to `<output>/<RequestPath>/<relative>`. See [Asset folders](export-and-serving.md#asset-folders).

## Path base

`BevelOptions.PathBase` (default empty) is a URL prefix for sites hosted under a sub-path. It is normalised to `/segment[/segment]` with no trailing slash. `"/"` and empty mean none. `?`, `#`, `{` and `}` throw.

- `ISiteLinks.To(...)` prefixes it. `ISiteLinks.Asset(path)` prefixes root-relative paths (`/css/site.css`) and returns absolute URLs unchanged.
- It wins over `HttpRequest.PathBase`. When it is empty, live requests use the request's `PathBase`.
- Export layout is unchanged. Files are written at unprefixed paths. Pages render with `HttpRequest.PathBase` set to the option.
- Bevel never calls `UsePathBase`. Call `app.UsePathBase("/repo")` yourself when serving live. Bevel and the exported file server then see unprefixed paths.

## Route metadata

```csharp
public sealed record BevelRouteInfo(
    string Path, bool IsPage, string? ContentType, bool IsExported,
    Type? PageType, Type? ItemType, object? Item);

Task<IReadOnlyList<BevelRouteInfo>> BevelEndpointRegistry.GetRoutesAsync(IServiceProvider, CancellationToken = default)
```

- One entry per route. `.html` and `/index.html` aliases are not listed, and a paged root route appears once.
- `IsPage` is true for `MapStatic<TPage>` and `MapStaticPaged`. `/404.html` is a page. Skip it yourself in a sitemap.
- `ContentType` is `text/html` for pages. For handler routes it is inferred from the file extension, or `null`.
- `IsExported` is false for routes with `ExcludeFromStaticExport()`.
- `Path` is route-relative and never includes `PathBase`.
- `GetAllRoutesAsync` returns the paths of exported routes only.

## The data graph

Bevel builds a graph of every dataset, with edges from `[DependsOn]` and `[Reference]`. It validates the graph, then runs datasets in layers. `[LoadOrder]` and `Order` only break ties inside a layer. The build prints the result:

```
data graph: [Authors, Site] -> [Posts] -> [Posts.Tags] -> [Metrics]
```

Each dataset is stored as a UTF-8 JSON file embedded in the assembly as a resource (`Bevel.Data.<Namespace>.<Dataset>.<hash>.json`, written to `obj/.../Bevel/data/`) and read once, on first use, through a source-generated `System.Text.Json` context. The generated C# stays small however much content you have. Every dataset is serialized and read back during the build to make sure nothing is lost.

## Stats

`await app.GetBevelStatsAsync()` (an extension on `IHost`, so `WebApplication` works) returns a `BevelStats`:

Sample output of `LogStats` (or `stats.WriteTo`):

```text
Bevel (built for Production, data step 808 ms, last data run)
  Dataset           Kind      Items  Files    Time  Removed
  Authors           json          2      1   16 ms
  Navigation        xml           6      1    8 ms
  Releases          loader       14      1   19 ms
  Site              yaml          1      1   22 ms
  Posts             markdown      4      5  105 ms  1 by DropDrafts
  Posts.Archive     group         1           4 ms
  Posts.Categories  group         3           3 ms
  Posts.Tags        group         6           0 ms
  Metrics           loader        1           1 ms
  Routes: 19 pages, 3 files (22 exported, 0 excluded)
  Export: 22 written, 0 unchanged, 0 deleted (123.5 KB)
```

`Time` is the time spent on each dataset (load plus processors). The header always describes the last time the data step actually ran: builds that find nothing changed skip the step and keep those numbers.

| Member | Meaning |
| --- | --- |
| `Environment`, `DataStepDuration` | The environment the build-time code ran under and how long the whole data step took (including compiling `Data/**/*.cs`). |
| `Datasets` | One `BevelDatasetStats` per dataset in build order: `Name` (`Posts.Tags` for groups), `Kind` (`markdown`, `json`, `yaml`, `xml`, `loader`, `group`), `Items` (1 for a single object), `Files` (source files read; for a loader, files it registered), `Removed` (items removed, by processor name), `LoadTime` (reading, binding, ordering, `[Unique]`, references) and `ProcessorTime` (inside processors). The table shows their sum as `Time`. |
| `Warnings` | `BevelWarningStats` (`Code`, `Message`) raised during the data step. |
| `Routes` | `BevelRouteStats`: `Pages`, `Files` (other routes), `Exported`, `Excluded`. |
| `Export` | `BevelExportStats` (`Written`, `Unchanged`, `Deleted`, `TotalBytes`) of the last export in this process, otherwise `null`. |

`stats.WriteTo(TextWriter)` writes a compact table (invariant culture) and `ToString()` returns the same text. `BevelOptions.LogStats = true` logs it as one `Information` message, category `Bevel`, after the app starts (not in export mode) and after every export, including an explicit `ExportStaticSiteAsync()`.

The build records the dataset numbers, timings and warnings as JSON in a separate generated file, `BevelStats.g.cs` (a hidden `BevelDataStatsAttribute`; do not use it by hand), so changing timings never counts as a data change. Several data assemblies are merged, one entry per assembly.

## Incremental build

The `BevelPrebuild` target has inputs and outputs, so MSBuild skips it when nothing changed. Inputs: `Data/**/*` (all formats), `appsettings*.json`, `bevel.json`, the project file, the prebuild tool, the generated `.rsp` files, and every file the prebuild recorded in `obj/.../Bevel/bevel-inputs.txt` (files a source read, plus wildcard folders). The generated `BevelData.g.cs` stays in `Compile` when the target is skipped.

- Files read through `context.Read*Async` helpers are registered automatically: single-file helpers register the file, directory helpers register the directory (recursively for `SearchOption.AllDirectories`) and every file they read.
- A loader that reads files itself must register them: `context.RegisterInputFile(path)`, `context.RegisterInputDirectory(path)` (a folder listing) or `context.RegisterRecursiveInputDirectory(path)` (a folder read recursively). Without that, editing the file does not rerun the step.
- Do not use the clock (`DateTime.Now`) in a loader or processor to decide something that should change over time. The result is frozen in the generated data and incremental builds reuse it, so it goes stale. Store the value (for example a support phase) in the source data, or set `BevelPrebuildAlwaysRun`.
- `BevelPrebuildAlwaysRun` (default `false`): set `true` when a loader reads a database or API. The target then runs every build.
- `dotnet build --no-incremental` and rebuilds also run it.
- `dotnet watch` watches `Data/**/*` (except `.cs`, which are already compile items) and `bevel.json`.
- Prebuild now sees your package references. Before, the reference list was written too early and was always empty.

## Build-time services

Prebuild compiles `Data/**/*.cs` on its own, using your project's global usings (including the SDK's implicit usings), `LangVersion`, `Nullable` and `DefineConstants`. Types from your other project folders are not visible there. A global using whose namespace prebuild cannot find is skipped and logged.

Loaders can take constructor dependencies. Register them in one shared method:

```csharp
public static IServiceCollection AddBlogServices(this IServiceCollection services, IConfiguration config)
{
    services.Configure<BlogOptions>(config.GetSection("Blog"));
    services.AddSingleton<IReadingTimeCalculator, ReadingTimeCalculator>();
    return services;
}

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        => services.AddBlogServices(configuration);
}

// Program.cs
builder.Services.AddBlogServices(builder.Configuration);
```

- Configuration follows `WebApplication.CreateBuilder`: `appsettings.json`, `appsettings.{Environment}.json`, user secrets (Development only), then environment variables. The content root is the project directory.
- The environment comes from `ASPNETCORE_ENVIRONMENT`, then `DOTNET_ENVIRONMENT`, then the `BevelEnvironment` property. The MSBuild targets resolve this once, pass the result to the build step and track it as an input, so changing it reruns the step. The generated `[assembly: BevelDataRegistration(..., Environment = "...")]` records it, and an export of data built for `Development` logs a warning.
- Built in: `IConfiguration`, `IHostEnvironment`, `BevelLoadContext` and `ILogger<T>`.
- Each loader runs in its own scope.
- Packages used by `Data/**/*.cs` (EF Core, Microsoft.Data.Sqlite) load in an isolated context. A package that needs a newer `Microsoft.Extensions.*` assembly than the SDK ships will not work at build time.

Trade-offs: the build needs access to the database or service the loaders use, CI included. Secrets are read at build time and loader output is embedded in generated code. The data is as of the last build.

Compare this with runtime delegates such as `app.MapStatic<TPage>(pattern, (ShopDb db) => ...)`. Those resolve from the app's real container when the page renders, so they see everything `Program.cs` configured.

### Example: a CSV loader

For example, a loader can read a CSV of .NET releases with [CsvHelper](https://joshclose.github.io/CsvHelper/). The loader registers the file because it reads it itself.

```csharp
using System.Globalization;
using CsvHelper;

public sealed record DotNetRelease(string Version, DateOnly Released, string SupportPhase)
{
    // From the recorded phase, not from DateTime.Now.
    public bool IsSupported => SupportPhase == "active";
}

public sealed class DotNetReleasesLoader : IBevelDataLoader<IReadOnlyList<DotNetRelease>>
{
    public string Name => "Releases";

    public Task<IReadOnlyList<DotNetRelease>> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var path = context.ResolvePath("Data/Releases/dotnet-releases.csv");
        context.RegisterInputFile(path); // we read the file ourselves, so register it

        using var reader = CsvReader.FromFile(path);
        var released = reader.GetFieldIndex("Released");
        var releases = new List<DotNetRelease>();
        while (reader.Read())
            releases.Add(new DotNetRelease(
                reader.GetString("Version"),
                reader.Parse<DateOnly>(released, CultureInfo.InvariantCulture),
                reader.GetString("SupportPhase")));
        return Task.FromResult<IReadOnlyList<DotNetRelease>>(releases);
    }
}
```

The output is `data.Releases` in any page. Types and packages the loader uses must be declared under `Data/` or be package references, because the data step compiles only `Data/**/*.cs`.

## Routing errors

Mistakes fail at the `MapStatic` call, not at export. Examples:

- `items delegate returns string, which is not a collection of items.`
- `the items are TagInfo, but PostPage has no [Parameter] that can receive a TagInfo.`
- `route token '{Nope}' does not match any property of BlogPost. Available properties: ...`

Link errors fail the export:

- No mapping renders the type: add a `MapStatic`.
- Two mappings render the type: use `Links.To<TPage>(item)`.
- `No page '/posts/nope' exists`: fix the value.

`{Date:yyyy}` formats a token, and `{Author.Handle}` walks nested properties. In Development, Bevel logs one line per mapping at startup.
