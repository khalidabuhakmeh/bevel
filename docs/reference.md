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

## The data graph

Strop builds a graph of every dataset, with edges from `[StropDependsOn]` and `[StropReference]`. It validates the graph, then runs datasets in layers. `[StropOrder]` and `Order` only break ties inside a layer. The build prints the result:

```
data graph: [Authors, Site] -> [Posts] -> [Tags] -> [Metrics]
```

Each dataset is stored as a UTF-8 JSON literal in generated code and read once, on first use, through a source-generated `System.Text.Json` context. Every dataset is serialized and read back during the build to make sure nothing is lost.

## Build-time services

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
