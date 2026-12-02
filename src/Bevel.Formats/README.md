# Bevel.Formats

> **Preview (pre-1.0):** the public API may change.

All optional data formats for [Bevel](https://khalidabuhakmeh.github.io/bevel/) in one package. It depends on [`Bevel.Csv`](https://www.nuget.org/packages/Bevel.Csv) (`.csv`, `.tsv`) and [`Bevel.Toml`](https://www.nuget.org/packages/Bevel.Toml) (`.toml`).

```bash
dotnet add package Bevel.Formats
```

## Set it up

Call it from `IBevelDataStartup.ConfigureServices`.

```csharp
using Bevel.Formats;

services.AddBevelFormats(csv => csv.TrimFields = true);
```

`AddBevelFormats` calls `AddBevelCsv` and `AddBevelToml`. The optional argument configures the CSV reader. Calling it together with `AddBevelCsv` or `AddBevelToml` is safe: each reader is registered once.

JSON Lines (`.jsonl`, `.ndjson`), `.env` and `.ini` are built into Bevel and need no package.

## License

Parsing uses [CsvHelper](https://github.com/JoshClose/CsvHelper) (MS-PL / Apache-2.0) and [Tomlyn](https://github.com/xoofx/Tomlyn) (BSD-2-Clause).
