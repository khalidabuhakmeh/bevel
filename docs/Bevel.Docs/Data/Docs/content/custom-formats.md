---
title: Teach Bevel a new format
description: Add any text format to Bevel datasets by writing a small format reader, with no loader and no changes to your records.
order: 13
since: "0.3"
label: Advanced
labelTone: ink
---

If your data uses a text format Bevel does not read, such as a `.kv` file, write a format reader. A format reader is one small class, and your records and `[DataSource]` attributes work as usual.

```csharp title="Data/KeyValueReader.cs"
using System.Text.Json.Nodes;

public sealed class KeyValueReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".kv"];

    public JsonNode? Read(BevelFormatSource source)
    {
        var obj = new JsonObject();
        var lines = source.Text.Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries
                | StringSplitOptions.TrimEntries);
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.StartsWith('#')) continue;
            if (line.Split('=', 2) is not [var key, var value])
                throw new BevelFormatException(
                    "expected 'key = value'",
                    line: i + 1,
                    column: 1);
            obj[key.Trim()] = value.Trim();
        }
        return obj;
    }
}
```

Put that class in `Data/` and any `.kv` file behaves like JSON or YAML:

```text title="Data/Site/site.kv"
# Site settings
title = The Bevel Dispatch
tagline = Essays on ASP.NET Core
```

```csharp title="Data/Site/SiteConfig.cs"
[DataSource("Site", "./site.kv")]
public sealed record SiteConfig(string Title, string Tagline);
```

Bevel handles binding, `[Required]`, `[Unique]`, `[Reference]`, processors, groups, globs, and incremental input tracking.

<Screenshot Src="/img/content/custom-format-flow-light.png" Dark="/img/content/custom-format-flow-dark.png" Alt="Diagram showing custom .books files parsed by an IBevelFormatReader returning JsonNode? and feeding straight into validation, [Reference], [GroupBy], and ISiteData." Caption="Custom format readers plug into the exact same validation and ISiteData pipeline." />

## What a reader does

A format reader converts one file's text into a `JsonNode`. Return the same shapes Bevel already binds:

| The reader returns | The dataset is |
| --- | --- |
| A `JsonObject` | A single `T` for a file path, or one item per file for a glob |
| A `JsonArray` of `JsonObject` | An `IReadOnlyList<T>` for a file path |

> [!NOTE]
> Bevel already reads JSON, YAML, XML, Markdown, JSON Lines, `.env`, and INI. Optional packages add CSV, TSV, and TOML (see <xref:extensions/bevel-formats>). Write a custom reader only for other text formats or to override a built-in reader.

If a file is invalid, throw `BevelFormatException` with a message, line, and column (as shown in `KeyValueReader` above). The build fails with [[BEVEL099]], naming the reader, file path, and line. For non-fatal warnings, call `source.Context.ReportWarning(code, message, source.Path, line)`.

If a parsed file is missing a required member or repeats a `[Unique]` key, Bevel reports [[BEVEL092]] or [[BEVEL079]] just like JSON or YAML.

## Register a reader

Pick one registration style per reader:

::: tabs
### In `Data/` (site-local)
Any public class implementing `IBevelFormatReader` inside `Data/**/*.cs` is discovered and registered automatically. No startup code is needed.

### In `DataStartup` (package or override)
Use `AddBevelFormat<TReader>()` when shipping a reader in a NuGet package or replacing a built-in reader:

```csharp title="Data/DataStartup.cs" nocompile
public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelFormat<KeyValueReader>();
}
```
:::

Readers are singletons and can take services from your `IBevelDataStartup` constructor injection. If a reader uses a third-party parser package (such as `Tomlyn` or `CsvHelper`), add that `<PackageReference>` to your `.csproj` — the prebuild compiles `Data/**/*.cs` against your project's package references.

## Rules to know

- **One reader per extension.** Two readers claiming the same extension fail the build with [[BEVEL100]].
- **Core JSON and YAML are protected.** Replacing `.json`, `.yaml`, or `.yml` requires `AddBevelFormat<TReader>(replaceBuiltIn: true)`. You cannot replace `.md`, `.markdown`, or `.xml`.
- **`.jsonl`, `.ndjson`, `.env`, and `.ini` can be replaced silently.** Registering a reader for them overrides Bevel's built-in reader with no flag and no [[BEVEL100]].
- **Extensions are case-insensitive** and include the leading dot.
- **Unknown extensions** fail with [[BEVEL098]] and list every supported extension.
- **Globs bind one object per file.** To combine multiple files into one list, use a <xref:content/loaders>.

## Format reader or loader?

Choose based on where the data comes from:

| You have | Write |
| --- | --- |
| Files in a text format (one object or list per file) | A format reader |
| Data from a database, HTTP API, or multiple datasets | A loader (<xref:content/loaders>) |
| A reusable format shared across sites | A format reader in a NuGet package |

## Related

- <xref:content/json-yaml-xml>
- <xref:content/more-formats>
- <xref:extensions/bevel-formats>
- <xref:content/loaders>
- <xref:content/required-and-unique>
