---
title: Bevel.Csv
description: Load CSV and TSV files as lists of typed records with the optional Bevel.Csv package and its header, delimiter and type options.
order: 7
since: "0.5"
---

Use Bevel.Csv when your data lives in a spreadsheet. Each row becomes one typed record.

```bash title="Terminal"
dotnet add package Bevel.Csv
```

```csharp title="Data/DataStartup.cs" nocompile
using Bevel.Csv;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelCsv(o => o.TrimFields = true);
}
```

```csharp title="Data/Sponsors/Sponsor.cs"
[DataSource("Sponsors", "./sponsors.csv", OrderBy = "Name")]
public sealed record Sponsor(
    string Name,
    string Tier,
    string Url,
    int? Booth = null);
```

Read the loaded rows in any Razor page through `ISiteData`:

```razor title="Pages/SponsorsPage.razor"
@inject ISiteData Data

<ul>
  @foreach (var sponsor in Data.Sponsors)
  {
    <li>
      <a href="@sponsor.Url">@sponsor.Name (@sponsor.Tier)</a>
    </li>
  }
</ul>
```

`Bevel.Csv` adds a `.csv` and `.tsv` reader built on [CsvHelper](https://github.com/JoshClose/CsvHelper). Each row becomes an object keyed by header name, so the file binds as `IReadOnlyList<T>`. Calling `AddBevelCsv` more than once keeps a single reader. For CSV, TSV, and TOML in one call, see <xref:extensions/bevel-formats>.

```text title="Data/Sponsors/sponsors.csv"
name,tier,url,booth
Northwind Cloud,gold,https://example.com/northwind,12
Tailspin Tools,community,https://example.com/tailspin,
```

## Options

| Option            | Default        | What it does                                                                                                                                                                         |
|-------------------|----------------|--------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Delimiter`       | `null`         | A single ASCII character, other than a quote or a line break. `null` picks `,` for `.csv` and a tab for `.tsv`. Anything else fails the build with [[BEVEL099]] when a file is read. |
| `HasHeaderRecord` | `true`         | The first row holds column names. Without a header, columns are `Column1`, `Column2` and so on.                                                                                      |
| `InferTypes`      | `true`         | Turns numbers, booleans and empty fields into typed values (see below). When `false`, every value is a string.                                                                       |
| `TrimFields`      | `false`        | Trims whitespace around fields.                                                                                                                                                      |
| `Extensions`      | `.csv`, `.tsv` | The extensions the reader handles, each with a leading dot.                                                                                                                          |

## Type inference

With `InferTypes` on, a field becomes:

- an integer or decimal number, read with the invariant culture (`12`, `-3`, `1.5`);
- a boolean for `true` or `false`;
- `null` when the field is empty.

All remaining cell values stay strings. Values that look like numbers but could lose meaning are kept as text on purpose: `007`
(leading zero), `+1`, `1e3` and dates such as `2027-05-12`. Bevel's binder converts those strings to `DateOnly`,
`DateTime` and similar types when your record asks for them. Turn `InferTypes` off if a column mixes forms, then convert
in the record.

## Errors

A row with a different number of fields than the header, an empty or duplicate header (compared ignoring case, so
`Name,name` fails), or an unterminated quote fails the build with [[BEVEL099]], the file and the line. The column is
always reported as 1, because the parser does not give a field position.

## Related

- <xref:extensions/bevel-formats>
- <xref:content/custom-formats>
- <xref:content/json-yaml-xml>
