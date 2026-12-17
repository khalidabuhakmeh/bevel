---
title: Teach Bevel a new format
description: Add any text format to Bevel datasets by writing a small format reader, with no loader and no changes to your records.
order: 13
since: "0.3"
label: Advanced
labelTone: ink
---

If your data is in a format Bevel does not read, such as a `.kv` file, write a format reader. It is a small class, and your record and `[DataSource]` stay the same.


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
        foreach (var line in lines)
            if (line.Split('=', 2) is [var key, var value])
                obj[key.Trim()] = value.Trim();
        return obj;
    }
}
```

Put that class in `Data/` and a `.kv` file works like a JSON or YAML file:

```text title="Data/Site/site.kv"
title = The Bevel Dispatch
tagline = Essays on ASP.NET Core
```

```csharp title="Data/Site/SiteConfig.cs"
[DataSource("Site", "./site.kv")]
public sealed record SiteConfig(string Title, string Tagline);
```

Bevel does the rest: binding, required values, `[Unique]`, `[Reference]`, processors, groups, globs and input tracking.

## What a reader does

> [!NOTE]
> Bevel already reads JSON, YAML, XML, Markdown, JSON Lines, `.env` and INI, and the optional packages read CSV, TSV and TOML (see <xref:extensions/bevel-formats>). Write your own reader for any other text format, or to replace one of these. The TOML and CSV examples below show how a reader works; you do not need them if you use the packages.

A reader turns the text of one file into a `JsonNode`. Return the same shapes Bevel already understands:

| The reader returns | The dataset is |
|---|---|
| a `JsonObject` | a single `T` for a file path, one item per file for a glob |
| a `JsonArray` of `JsonObject` | an `IReadOnlyList<T>` for a file path |

Bevel reads the file for you, so it is already tracked as a build input. Editing it, adding a file that matches a glob (also in a new nested folder), and deleting one all rerun the prebuild.

If the file is invalid, throw `BevelFormatException` with a message, and a line and column when you know them:

```csharp nocompile
throw new BevelFormatException(
    "expected 'key = value'",
    line: 3,
    column: 1);
```

The build fails with BEVEL099, the reader name, the file path, and the line. For warnings that should not stop the build, call `source.Context.ReportWarning(code, message, source.Path, line)`.

## Register a reader

There are two ways. Pick one per reader.

**Declare it in `Data/`.** Any public class that implements `IBevelFormatReader` in `Data/**/*.cs` is registered on its own. This is the way for a site.

**Register it in your startup.** Use this when the reader lives in a package, or you want to replace a built-in reader. Reuse the startup from <xref:content/loaders>:

```csharp title="Data/DataStartup.cs" nocompile
public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelFormat<TomlReader>();
}
```

A package can ship the call as its own extension method, so a site writes `services.AddMyTomlFormat()`.

Readers are singletons. They can take other registered services in their constructor.

## Example: TOML

A TOML reader needs a TOML parser. This one uses [Tomlyn](https://github.com/xoofx/Tomlyn). Add the package to the project that holds the reader. The prebuild compiles `Data/**/*.cs` against the project's package references, so a site can keep the reader in `Data/` and add the package to its `.csproj`.

```xml title="MySite.csproj" nocompile
<ItemGroup>
  <PackageReference Include="Tomlyn" Version="*" />
</ItemGroup>
```

```csharp title="Data/TomlReader.cs" nocompile
using Bevel;
using System.Text.Json.Nodes;
using Tomlyn;
using Tomlyn.Model;

public sealed class TomlReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".toml"];

    public JsonNode? Read(BevelFormatSource source)
    {
        try
        {
            return ToNode(
                TomlSerializer.Deserialize<TomlTable>(source.Text));
        }
        catch (TomlException ex)
        {
            throw new BevelFormatException(
                ex.Message,
                ex.Line ?? 0,
                ex.Column ?? 0,
                ex);
        }
    }

    private static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        TomlTable table => new JsonObject(
            table.Select(p =>
                KeyValuePair.Create(p.Key, ToNode(p.Value)))),
        TomlTableArray tables => new JsonArray(
            tables.Select(t => ToNode(t)).ToArray()),
        TomlArray array => new JsonArray(
            array.Select(ToNode).ToArray()),
        bool b => JsonValue.Create(b),
        long l => JsonValue.Create(l),
        double d => JsonValue.Create(d),
        // strings and dates stay strings; binding converts them
        _ => JsonValue.Create(value.ToString())
    };
}
```

Now a TOML file is a dataset:

```toml title="Data/Speakers/ada.toml"
slug = "ada"
name = "Ada Lovelace"
links = ["https://example.com/ada"]
```

```csharp title="Data/Speakers/Speaker.cs"
[DataSource("Speakers", "./speakers/**/*.toml", OrderBy = "Name")]
public sealed record Speaker(
    [property: Unique] string Slug,
    string Name,
    string[]? Links = null);
```

Every file is one `Speaker`, in any folder below `speakers`. A missing `name` fails the build with BEVEL092, and a repeated `slug` fails with BEVEL079, as with any other format.

## Example: CSV

A CSV file is a list. The first row names the members.

```csharp title="Data/SimpleCsvReader.cs"
using System.Text.Json.Nodes;

public sealed class SimpleCsvReader : IBevelFormatReader
{
    public IReadOnlyCollection<string> Extensions => [".csv"];

    public JsonNode? Read(BevelFormatSource source)
    {
        var lines = source.Text.Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries
                | StringSplitOptions.TrimEntries);
        if (lines.Length == 0)
            throw new BevelFormatException(
                "the file has no header row",
                1);
        var header = lines[0].Split(',');
        var rows = new JsonArray();
        for (var i = 1; i < lines.Length; i++)
        {
            var cells = lines[i].Split(',');
            if (cells.Length != header.Length)
                throw new BevelFormatException(
                    $"expected {header.Length} values "
                        + $"but found {cells.Length}",
                    i + 1);
            var row = new JsonObject();
            for (var c = 0; c < header.Length; c++)
                row[header[c].Trim()] = cells[c].Trim();
            rows.Add(row);
        }
        return rows;
    }
}
```

This one does not handle quoted commas. For real CSV, call a library such as CsvHelper inside `Read` the same way the TOML reader calls Tomlyn.

```csharp title="Data/Releases/Release.cs"
[DataSource("Releases", "./releases.csv")]
public sealed record Release(
    string Version,
    DateOnly Released,
    int Downloads);
```

Cells are strings. Binding converts them to numbers, dates, and booleans, as it does for YAML.

## Rules to know

- **One reader per extension.** Two readers for `.csv` fail the build with BEVEL100.
- **Core JSON and YAML are protected.** A reader for `.json`, `.yaml` or `.yml` is an error unless you register it with `AddBevelFormat<TReader>(replaceBuiltIn: true)`. You cannot replace `.md`, `.markdown` or `.xml`, because Bevel reads those itself (see <xref:content/markdown>).
- **`.jsonl`, `.ndjson`, `.env` and `.ini` are soft built-ins.** Bevel reads them (see <xref:content/more-formats>), and a reader you register for one of them replaces Bevel's silently. No `replaceBuiltIn` flag, no BEVEL100. Two readers of your own for the same extension still fail with BEVEL100.
- **Extensions are case-insensitive** and written with a leading dot.
- **An unknown extension** fails with BEVEL098 and lists every extension Bevel can load.
- **Globs bind one object per file.** To read a list from many files, point `[DataSource]` at each file or merge them in a loader.
- **Text only.** A reader gets the file as text. To keep a Markdown-like body next to structured fields, return it as a member such as `Body`.

## Format reader or loader?

| You have | Write |
|---|---|
| Files in a text format, one object or a list per file | A format reader |
| Data from a database, an API or several datasets | A loader (<xref:content/loaders>) |
| A format you want to share with other sites | A format reader in a package |

A reader only parses. Everything after parsing (types, required members, references, processors) stays the same as with JSON and YAML, so you don't rewrite it.

## Related

- <xref:content/json-yaml-xml>
- <xref:content/more-formats>
- <xref:extensions/bevel-formats>
- <xref:content/loaders>
- <xref:content/required-and-unique>
