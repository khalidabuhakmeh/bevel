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

```csharp nocompile
using Bevel.Toml;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelToml();
}
```

```csharp
[DataSource("Venue", "./venue.toml")]
public sealed record Venue(
    string Name,
    string Address,
    string DoorsOpen,
    IReadOnlyList<string> Transit);
```

Core Bevel does not read TOML. `Bevel.Toml` adds a reader for `.toml`, built
on [Tomlyn](https://github.com/xoofx/Tomlyn). A `.toml` file is one object, so a file path gives a single `T` and a glob
gives one item per file. Calling `AddBevelToml` more than once keeps one reader. Prefer one call for every format?
See <xref:extensions/bevel-formats>.

```toml title="Data/Venue/venue.toml"
name = "Harbor Hall"
address = "1 Quay Street"
doorsOpen = 2027-05-12T08:00:00
transit = ["Quay Street tram", "Harbor ferry"]
```

Bevel matches keys to record members by name, ignoring case, so write the key `doorsOpen` (or `doorsopen`) for
`DoorsOpen`. A key such as `doors_open` does not match.

## Mapping

| TOML                                                      | Becomes                                                    |
|-----------------------------------------------------------|------------------------------------------------------------|
| table, inline table                                       | object                                                     |
| array, array of tables                                    | list                                                       |
| integer, float                                            | number                                                     |
| boolean                                                   | boolean                                                    |
| string                                                    | string                                                     |
| offset date-time, local date-time, local date, local time | an ISO-8601 **string** that keeps its precision and offset |

Date-times are strings (`1979-05-27T07:32:00Z`, `1979-05-27`, `07:32:00`). Bind them to a `string`, or to `DateTime`,
`DateOnly` or `TimeOnly` and let the binder convert.

- `nan` and `inf` are errors, because JSON cannot hold them. The error names the key path (such as `a.b.v` or `list[1]`)
  and has no line number.
- The root is always an object. A file that holds only `[[items]]` gives an object with an `items` list, so bind to that
  property or wrap it in a record with a list member.
- A repeated key is an error, because the file is parsed strictly.

## Errors

A syntax error or a duplicate key fails the build with [[BEVEL099]], the file, line, and column.

## Related

- <xref:extensions/bevel-formats>
- <xref:content/custom-formats>
- <xref:content/json-yaml-xml>
