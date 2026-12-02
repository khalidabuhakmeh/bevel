# Bevel.Toml

> **Preview (pre-1.0):** the public API may change.

Optional TOML support for [Bevel](https://khalidabuhakmeh.github.io/bevel/). A `.toml` file becomes one object.

```bash
dotnet add package Bevel.Toml
```

## Set it up

Call it from `IBevelDataStartup.ConfigureServices`. Calling it more than once is safe and keeps one reader.

```csharp
using Bevel.Toml;

services.AddBevelToml();
```

Then point a dataset at a `.toml` file with `[DataSource]`.

## Mapping

- Tables and inline tables become objects. Arrays and arrays of tables become lists.
- Integers become numbers, floats become numbers, booleans stay booleans.
- Offset date-times, local date-times, local dates and local times become ISO-8601 strings that keep their precision and offset (for example `1979-05-27T07:32:00Z`, `1979-05-27`, `07:32:00`).
- `inf` and `nan` are errors, because JSON cannot represent them. The error names the key path (such as `a.b.v` or `list[1]`) and has no line number.
- The root is always an object. A file with only `[[items]]` yields an object with an `items` list; bind to that property.

Syntax errors are reported as `BEVEL099` with the file, line and column.

## License

Parsing uses [Tomlyn](https://github.com/xoofx/Tomlyn), BSD-2-Clause.
