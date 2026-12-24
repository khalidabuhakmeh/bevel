---
title: Required values and Unique
description: Make members optional with defaults or nullable types, and fail the build on duplicate slugs with Unique.
order: 6
since: "0.1"
---

Bevel fails the build on missing values and duplicate slugs, so you catch bad content before deployment.

```csharp title="Data/Guides/Guide.cs"
public sealed record Guide(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    string Summary = "",
    string? Subtitle = null);
```

## Required and optional values

Every format (JSON, YAML, XML, Markdown, JSON Lines, `.env`, INI, and custom formats) binds strictly. How you declare a member determines what happens when a key is missing or null:

| Declaration | When missing or null |
| --- | --- |
| `string Title` (no default, not nullable) | Build fails with [[BEVEL092]]. |
| `required string Title` | Build fails with [[BEVEL092]]. |
| `[property: Required] string Title` | Build fails if missing, null, or empty/whitespace. |
| `string Summary = ""` | Uses the default value `""`. |
| `string? Subtitle = null` | Binds as `null`. |
| `Slug`, `SourcePath`, `RawMarkdown` | Filled by Bevel automatically. |
| `[Reference]` member | Controlled by `Required` (defaults to `true`). |
| `[Process]` member | Computed by your processor; fails with [[BEVEL092]] if still `null` when non-nullable. |

A missing value fails `dotnet build` and points straight to the file:

```text
Data/Guides/intro.md: error BEVEL092: Missing required member
  'Title' in dataset 'Guides'.
```

## Unique values

`[Unique]` requires a member's value to be unique across a `[DataSource]` list. Put it on a constructor parameter or property:

```csharp title="Data/Posts/Post.cs"
public sealed record Post(
    [Unique(IgnoreCase = true)] string Slug,
    [Unique] string Title,
    string RawMarkdown);
```

- A duplicate fails the build with [[BEVEL079]] and names both source files.
- **Use `IgnoreCase = true` for slugs.** Without it, `Intro` and `intro` are treated as distinct and can overwrite each other on case-insensitive hosts (Bevel warns with [[BEVEL089]]).
- Multiple members on one record can be `[Unique]`. Checks run after processors and `OrderBy`. Null values are skipped.
- `[Unique]` applies to `[DataSource]` lists only (not single-object datasets or C# loaders).

## Related

- <xref:content/nested-folders>
- <xref:content/processors>
- <xref:content/references>
