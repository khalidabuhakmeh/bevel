# Reference

More detail on the pieces the README only sketches.

## Declaring datasets

```csharp
[StropDataSource("Site", "./site.yaml", Order = 1)]
public sealed record SiteConfig(string Title, string Description);

[StropDataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);

[StropDataSource("Navigation", "./navigation.xml", Element = "link")]
public sealed record NavItem(string Label = "", string Href = "/", string Location = "header");
```

The extension picks the format: `.json`, `.yaml`/`.yml`, `.xml`, `.md`/`.markdown`. A directory means Markdown documents. A root array gives `IReadOnlyList<T>`. A root object gives `T`. XML elements bind constructor parameters by attribute or child-element name, ignoring case.

### Paths

- `./x` and `../x` resolve relative to the `.cs` file that declares the attribute.
- Anything else is relative to the project root, or absolute.
- The last segment may be a wildcard (`./*.md`). It matches files in that directory only, sorted by path. No matches gives an empty list. A missing directory is an error.

```text
Data/
  Site/        SiteConfig.cs   site.yaml
  Authors/     Author.cs       authors.json
  Navigation/  NavItem.cs      navigation.xml
  Posts/       BlogPost.cs     getting-started.md
```

## Markdown binding

`T` binds from the front matter plus `Slug`, `SourcePath`, `Html`, `RawMarkdown`, `Excerpt`, `WordCount`, `ReadingMinutes` and `Headings`. Matching ignores case, and missing optional members use their defaults. Document fields win, except `Slug`, which `slug:` in front matter can override.

`draft: true` skips a document unless `IncludeDrafts = true`. `OrderBy = "Date desc, Title"` sorts any list dataset. An unknown member fails the build.

## References

`[StropReference("Dataset")]` resolves a member from another dataset. It works on Markdown, JSON and YAML datasets, and the target becomes a dependency automatically.

- `From`: the source key. Defaults to `{member}Id`, then `{member}`.
- `Key`: the key in the target. Defaults to `Id`, matched as a string without regard to case. `1` matches `"1"`.
- `Required`: defaults to `true`. Empty keys, unknown ids and duplicate keys fail the build.

Lists (`Author[]`, `IReadOnlyList<Author>`) resolve from a list of keys. The snapshot stores keys only, so `post.Author` is the same instance as the item in `Data.Authors`.

## Groups

See the [changelog](../CHANGELOG.md) for what changed from the first version of this feature: renamed attributes, the `<Dataset>Collection` type and `Posts.Tags` dataset names.

A grouping attribute on a constructor parameter or property of a dataset's item type turns that property into a dataset of groups. A member declares its grouping attribute in one place: on the property, or on constructor parameters. A positional record declares it on the parameter. If a member has the attribute on both, or on several constructors with different options, the build fails with `STROP076`. The same attribute repeated identically on several constructors counts once. `[StropReference]` follows the same rule (`STROP078`).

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

Text groups trim values, skip empty ones, and merge values that have the same slug. `Text` is the first spelling Strop finds. Spellings that differ only in case or spacing merge silently. Spellings that differ in other ways but still share a slug (`Node.js` and `Node js`) merge too, with warning `STROP077` that lists them. `[GroupByDate]` has a required `GroupPeriod` (`Year`, `Month` or `Day`) and an optional `Format`. Slugs are `2026`, `2026-11` and `2026-11-25`. Default text is `2026`, `November 2026` and `November 25, 2026`, in the invariant culture. `Format` is a .NET date format applied to `Value` and changes only the text. `DateTime` and `DateTimeOffset` use the date as written, with no time-zone conversion. `[GroupByFlag]` takes the text for `true` and `false` (`Yes` and `No` by default). Null values are skipped.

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

The graph names a group dataset `Posts.Tags`. A loader that needs it declares `[StropDependsOn("Posts.Tags")]` and reads `context.Get<IReadOnlyList<Group<BlogPost>>>("Posts.Tags")`.

### Slugs

`StropSlug.Slugify` keeps letters and digits, removes accents and turns every other run of characters into one dash. It also spells out three symbols so common names stay distinct: `#` becomes `sharp`, `+` becomes `plus` and `&` becomes `and`. `C#` is `c-sharp`, `C++` is `c-plus-plus` and `R&D` is `r-and-d`. `ASP.NET Core` is still `asp-net-core`. Text that has no letters or digits becomes `item`.

**Compatibility.** Before this change, `#`, `+` and `&` were treated like any other punctuation, so `C#` produced `c` and `C++` produced `c`. They now produce `c-sharp` and `c-plus-plus`. Any slug you compute with `StropSlug.Slugify` can change if the input has one of these symbols. That covers group slugs and the links or paths your own code builds with it, so existing URLs may move. Update the links, or keep the old URLs working with a redirect:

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

Strop creates one grouper per attribute with the build-time service container, so constructor dependencies come from your `IStropDataStartup`. The type must be declared under `Data/`.

### Names

Group names are properties of the parent collection. They must be unique within the parent and cannot be `Count`, `Item`, `GetEnumerator` or an `object` member name. The names `<Item>Groups` and `<Dataset>Collection` are namespace-level and are checked against `ISiteData`, `SiteData` and your own types.

## The data graph

Strop builds a graph of every dataset, with edges from `[StropDependsOn]` and `[StropReference]`. It validates the graph, then runs datasets in layers. `[StropOrder]` and `Order` only break ties inside a layer. The build prints the result:

```
data graph: [Authors, Site] -> [Posts] -> [Posts.Tags] -> [Metrics]
```

Each dataset is stored as a UTF-8 JSON literal in generated code and read once, on first use, through a source-generated `System.Text.Json` context. Every dataset is serialized and read back during the build to make sure nothing is lost.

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

public sealed class DataStartup : IStropDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        => services.AddBlogServices(configuration);
}

// Program.cs
builder.Services.AddBlogServices(builder.Configuration);
```

- Configuration follows `WebApplication.CreateBuilder`: `appsettings.json`, `appsettings.{Environment}.json`, user secrets (Development only), then environment variables. The content root is the project directory.
- The environment comes from `ASPNETCORE_ENVIRONMENT`, then `DOTNET_ENVIRONMENT`, then the `StropEnvironment` property.
- Built in: `IConfiguration`, `IHostEnvironment`, `StropLoadContext` and `ILogger<T>`.
- Each loader runs in its own scope.
- Packages used by `Data/**/*.cs` (EF Core, Microsoft.Data.Sqlite) load in an isolated context. A package that needs a newer `Microsoft.Extensions.*` assembly than the SDK ships will not work at build time.

Trade-offs: the build needs access to the database or service the loaders use, CI included. Secrets are read at build time and loader output is embedded in generated code. The data is as of the last build.

Compare this with runtime delegates such as `app.MapStatic<TPage>(pattern, (ShopDb db) => ...)`. Those resolve from the app's real container when the page renders, so they see everything `Program.cs` configured.

## Routing errors

Mistakes fail at the `MapStatic` call, not at export. Examples:

- `items delegate returns string, which is not a collection of items.`
- `the items are TagInfo, but PostPage has no [Parameter] that can receive a TagInfo.`
- `route token '{Nope}' does not match any property of BlogPost. Available properties: ...`

Link errors fail the export:

- No mapping renders the type: add a `MapStatic`.
- Two mappings render the type: use `Links.To<TPage>(item)`.
- `No page '/posts/nope' exists`: fix the value.

`{Date:yyyy}` formats a token, and `{Author.Handle}` walks nested properties. In Development, Strop logs one line per mapping at startup.
