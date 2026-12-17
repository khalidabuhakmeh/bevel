---
title: Required values and Unique
description: Make members optional with defaults or nullable types, and fail the build on duplicate slugs with Unique.
order: 6
since: "0.1"
---

Bevel fails the build on missing values and duplicate slugs, so you hear about them before your readers do. This page shows how to mark what is optional and what must be unique.


```csharp
public sealed record Guide(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    string Summary = "",
    string? Subtitle = null);
```

## Required and optional values

Every format (JSON, YAML, XML, Markdown) is strict: a constructor parameter without a default and without `?` is required, and a missing value fails the build with [[BEVEL092]].

- **Optional:** parameters with a default (`string Summary = ""`), nullable members (`string? Subtitle`), members Bevel fills (`Slug`, `SourcePath`, `RawMarkdown`), `[Reference]` members (controlled by `Required`), and `[Process]` members.
- **Required:** all other constructor parameters and `required` properties. If a non-nullable reference member is still `null` after processors finish, the build fails with [[BEVEL092]].

## Unique values

`[Unique]` requires a member's value to be unique across a `[DataSource]` list (Markdown, JSON, YAML or XML). Put it on a constructor parameter or property.

```csharp
public sealed record Post(
    [Unique(IgnoreCase = true)] string Slug,
    [Unique] string Title,
    string RawMarkdown);
```

- A duplicate fails the build with [[BEVEL079]] and names both source files.
- **Use `IgnoreCase = true` for slugs.** Without it, `Intro` and `intro` are treated as distinct, which can overwrite each other on case-insensitive hosts (Bevel warns with [[BEVEL089]]).
- Several members on one record can be `[Unique]`, checked after processors and `OrderBy`. Null values are skipped.
- `[Unique]` applies to `[DataSource]` lists only (not single-object datasets or C# loaders).

## Related

- <xref:content/nested-folders>
- <xref:content/processors>
