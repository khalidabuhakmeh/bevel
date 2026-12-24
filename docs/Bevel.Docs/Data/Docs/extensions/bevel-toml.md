---
title: Bevel.Toml
description: Load TOML files as typed records with the optional Bevel.Toml package, including how date-times, arrays of tables, and errors map.
order: 8
since: "0.5"
---

Use Bevel.Toml for settings and content kept in TOML. Each file binds to a typed record, like JSON or YAML.

```bash title="Terminal"
dotnet add package Bevel.Toml
```

```csharp title="Data/DataStartup.cs" nocompile
using Bevel.Toml;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelToml();
}
```

```csharp title="Data/Venue/Venue.cs"
[DataSource("Venue", "./venue.toml")]
public sealed record Venue(
    string Name,
    string Address,
    string DoorsOpen,
    IReadOnlyList<string> Transit);
```

Read the loaded venue in any Razor page via `ISiteData`:

```razor title="Pages/VenuePage.razor"
@inject ISiteData Data

<h1>@Data.Venue.Name</h1>
<p>@Data.Venue.Address · Doors open @Data.Venue.DoorsOpen</p>
```

`Bevel.Toml` adds a `.toml` reader built on [Tomlyn](https://github.com/xoofx/Tomlyn). A `.toml` file is always a root object, so a file path binds to `T` and a glob binds one item per file. For CSV, TSV, and TOML in one call, see <xref:extensions/bevel-formats>.

```toml title="Data/Venue/venue.toml"
name = "Harbor Hall"
address = "1 Quay Street"
doorsOpen = 2027-05-12T08:00:00
transit = ["Quay Street tram", "Harbor ferry"]
```

Bevel matches keys to record members by name, ignoring case, so write `doorsOpen` (or `doorsopen`) for `DoorsOpen`. A key like `doors_open` does not match.

## Mapping

| TOML                                                      | Becomes                                                    |
|-----------------------------------------------------------|------------------------------------------------------------|
| table, inline table                                       | object                                                     |
| array, array of tables                                    | list                                                       |
| integer, float                                            | number                                                     |
| boolean                                                   | boolean                                                    |
| string                                                    | string                                                     |
| offset date-time, local date-time, local date, local time | an ISO-8601 **string** that keeps its precision and offset |

Date-times are strings (`1979-05-27T07:32:00Z`, `1979-05-27`, `07:32:00`). Bind them to `string`, or to `DateTime`, `DateOnly`, or `TimeOnly`.

- `nan` and `inf` fail the build because JSON cannot hold them.
- A repeated key fails the build strictly.
- Because the root is always an object, a file containing only `[[items]]` binds to a wrapper record with an `Items` property:

```toml title="Data/Links/links.toml"
[[items]]
label = "Docs"
href = "/docs"
```

```csharp title="Data/Links/LinkSet.cs"
public sealed record LinkItem(string Label, string Href);

[DataSource("Links", "./links.toml")]
public sealed record LinkSet(IReadOnlyList<LinkItem> Items);
```

## Errors

A syntax error or a duplicate key fails the build with [[BEVEL099]], the file, line, and column.

## Related

- <xref:extensions/bevel-formats>
- <xref:content/custom-formats>
- <xref:content/json-yaml-xml>
