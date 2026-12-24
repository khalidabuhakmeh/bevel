---
title: Bevel.Formats
description: Add CSV, TSV and TOML to Bevel with one package and one AddBevelFormats call, plus a map of every format Bevel can read.
order: 6
since: "0.5"
---

Bevel.Formats is the shortest way to read CSV, TSV, and TOML together. Install the package, add one call, and the file
extensions work in any `[DataSource]`.

```bash title="Terminal"
dotnet add package Bevel.Formats
```

```csharp title="Data/DataStartup.cs" nocompile
using Bevel.Formats;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelFormats(csv => csv.TrimFields = true);
}
```

Then declare `.csv`, `.tsv`, or `.toml` records directly:

```csharp title="Data/Sponsors/Sponsor.cs"
[DataSource("Sponsors", "./sponsors.csv", OrderBy = "Name")]
public sealed record Sponsor(string Name, string Tier);
```

`Bevel.Formats` is a meta-package. It depends on <xref:extensions/bevel-csv> and <xref:extensions/bevel-toml>, and
`AddBevelFormats` calls `AddBevelCsv` and `AddBevelToml` for you. The optional argument configures the CSV reader.

Mixing extension registrations is safe. If you already called `AddBevelCsv(...)`, `AddBevelFormats()` keeps one CSV reader and applies every
callback in order.

## Every format at a glance

| Extension                               | Needs        | Shape                                               |
|-----------------------------------------|--------------|-----------------------------------------------------|
| `.json`, `.yaml`, `.yml`, `.xml`, `.md` | nothing      | object or list                                      |
| `.jsonl`, `.ndjson`                     | nothing      | list (see <xref:content/more-formats>)              |
| `.env`, `.ini`                          | nothing      | object of strings (see <xref:content/more-formats>) |
| `.csv`, `.tsv`                          | `Bevel.Csv`  | list                                                |
| `.toml`                                 | `Bevel.Toml` | object                                              |

## Not supported

Bevel reads text. Binary formats such as Parquet, Excel workbooks, and SQLite are out of scope. If you need one, write a loader (<xref:content/loaders>) or a reader for a text export.

## Related

- <xref:content/custom-formats>
- <xref:content/more-formats>
