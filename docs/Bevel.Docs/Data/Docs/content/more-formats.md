---
title: JSON Lines, .env and INI
description: Load JSON Lines, .env and INI files into typed records. All three are built into Bevel, so you don't need any extra packages.
order: 4
since: "0.5"
---

Use JSON Lines, `.env`, and INI for logs, announcements, and flat settings files. All three are built in with no extra package, and support `[Required]`, `[Unique]`, references, and processors just like JSON and YAML.

```csharp title="Data/Announcements/Announcement.cs"
[DataSource(
    "Announcements",
    "./announcements.jsonl",
    OrderBy = "Date desc")]
public sealed record Announcement(
    [property: Unique] string Id,
    string Date,
    string Text);
```

For CSV, TSV, and TOML, see <xref:extensions/bevel-formats>.

::: tabs
### JSON Lines
`.jsonl` and `.ndjson` hold one JSON object per line, producing a list (`IReadOnlyList<T>`):

```json title="Data/Announcements/announcements.jsonl"
{"id":"sched","date":"2027-03-01","text":"Schedule is live."}
{"id":"seats","date":"2027-03-15","text":"Workshops open Apr 1."}
```

- Blank lines are skipped. Comments and trailing commas are not valid JSON and fail the build.
- Every line must be a single JSON object. An invalid line fails the build with [[BEVEL099]] and its line number.

### .env
A `.env` file becomes one object (`T`). Every value is a string, so bind to `string` members.

```ini title="Data/Settings/app.env"
SITE_NAME="The Bevel Dispatch"
SUPPORT_EMAIL=hello@example.com # trailing comment
export REGION=eu
```

```csharp title="Data/Settings/AppEnv.cs"
[DataSource("AppEnv", "./app.env")]
public sealed record AppEnv(
    [property: Required] string SITE_NAME,
    string SUPPORT_EMAIL,
    string REGION);
```

`[property: Required]` checks for a non-empty value even if a JSON/YAML/env key is present as `""` (in addition to non-nullable binding).

- Lines that start with `#` are comments. A ` #` after an unquoted value starts a comment too.
- Values can be unquoted, `"double"` (with `\n`, `\"` and `\\` escapes), or `'single'` (literal).
- A leading `export ` is allowed and ignored.
- Keys use letters, digits, `_`, `.`, and `-`, and do not start with a digit.
- There is no `${VAR}` interpolation, and Bevel never reads the process environment for you.
- A repeated key reports the warning `ENV001`, and the last value wins.

> [!WARNING]
> A `.env` file often holds secrets, and Bevel writes every key-value pair from the file into generated code and your site. Never load a file with passwords, tokens, or API keys: they would end up in the generated data and in the exported HTML. Use `.env` for public settings only. For secrets, use user secrets or environment variables at run time (see <xref:content/build-environment>).

### INI
An `.ini` file becomes one object (`T`). Every value is a string.

```ini title="Data/Venue/venue.ini"
name = Harbor Hall

[wifi]
network = bevel-conf
hint: ask at the desk

[transit.tram]
line = Quay Street
```

```csharp title="Data/Venue/Venue.cs"
[DataSource("Venue", "./venue.ini")]
public sealed record Venue(
    string Name,
    WifiInfo Wifi,
    TransitInfo Transit);

public sealed record WifiInfo(string Network, string Hint);

public sealed record TransitInfo(TramInfo Tram);

public sealed record TramInfo(string Line);
```

- Keys before the first section sit on the root object.
- `[section]` becomes a nested object, and `[a.b]` nests one object in another.
- `=` and `:` both separate a key from its value. Values can be wrapped in matching quotes, which Bevel removes.
- Lines that start with `;` or `#` are comments.
- A section that has the same name as a key is an error.
- A repeated key reports the warning `INI001`, and the last value wins.
:::

## Replace a built-in reader

`.jsonl`, `.ndjson`, `.env`, and `.ini` are built-in readers you can replace without a flag or error (`.json`, `.yaml`, and `.yml` stay protected). Register your reader inside `Data/DataStartup.cs` and see <xref:content/custom-formats> for implementing `IBevelFormatReader`:

```csharp title="Data/DataStartup.cs" nocompile
public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddBevelFormat<MyEnvReader>();
}
```

## Related

- <xref:content/json-yaml-xml>
- <xref:content/custom-formats>
- <xref:extensions/bevel-formats>
