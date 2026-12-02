# Bevel.Csv

> **Preview (pre-1.0):** the public API may change.

Optional CSV and TSV support for [Bevel](https://khalidabuhakmeh.github.io/bevel/). Each row becomes an object keyed by the header, and the file is a list, like a JSON array.

```bash
dotnet add package Bevel.Csv
```

## Set it up

Call it from `IBevelDataStartup.ConfigureServices`. Calling it more than once is safe and keeps one reader.

```csharp
using Bevel.Csv;

services.AddBevelCsv(o => o.TrimFields = true);
```

Then point a dataset at a `.csv` or `.tsv` file with `[DataSource]`.

## Options

- `Delimiter`: `null` (default) picks `,` for `.csv` and tab for `.tsv`.
- `HasHeaderRecord` (default `true`). Without a header, columns are named `Column1`, `Column2`, and so on.
- `InferTypes` (default `true`): integers and decimals become numbers (invariant culture), `true`/`false` become booleans, empty fields become `null`. Values with leading zeros (`007`) stay strings, and dates are never inferred. When `false`, every value is a string.
- `TrimFields` (default `false`).
- `Extensions` (default `.csv`, `.tsv`).

A row with a different number of fields than the header, an empty or duplicate header (compared ignoring case, so `Name,name` fails), or an unterminated quote is an error reported as `BEVEL099` with the file, line and column.

## License

Parsing uses [CsvHelper](https://github.com/JoshClose/CsvHelper), dual-licensed MS-PL / Apache-2.0.
