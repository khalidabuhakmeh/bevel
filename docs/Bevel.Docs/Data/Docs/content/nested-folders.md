---
title: Nested folders
description: Read Markdown from every folder below a root with the ** wildcard, and learn how index.md files get their slug.
order: 5
since: "0.1"
---

Use the `**` wildcard when your content lives in nested folders, such as docs organized by section. One dataset reads the entire tree.

```csharp title="Data/Guides/Guide.cs"
[DataSource("Guides", "./**/*.md")]
public sealed record Guide(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    string SourcePath,
    string RawMarkdown);
```

```tree
Guides/
├── Guide.cs
├── index.md
├── overview.md
├── intro/
│   └── index.md
└── advanced/
    └── tuning.md
```

## How paths map to slugs

Files are sorted alphabetically by their path with `/` separators, so order is identical across operating systems. The segment before the first wildcard is the root; wildcards are only allowed in the final segment.

| File path | `SourcePath` | Default `Slug` |
| --- | --- | --- |
| `Guides/index.md` | `index.md` | `index` (root file keeps `index`) |
| `Guides/overview.md` | `overview.md` | `overview` |
| `Guides/intro/index.md` | `intro/index.md` | `intro` (folder name) |
| `Guides/advanced/tuning.md` | `advanced/tuning.md` | `tuning` |

A `slug:` field in front matter always overrides the default slug. `SourcePath` is also populated for per-file JSON, YAML, and custom-format globs.

## Hidden files and symbolic links

Recursive reads silently skip hidden and system entries. Bevel never follows symbolic links (or Windows directory junctions); it skips them and logs a build message:

```text
Dataset 'Posts': skipped symbolic link 'content/shared' (symlinks are not followed).
```

## Catch slug clashes

`intro.md` next to `intro/index.md` produces two items with the slug `intro`. Because Bevel does not reject duplicate slugs by default, add `[Unique(IgnoreCase = true)]` on `Slug` (as shown at the top of this page) to fail the build with [[BEVEL079]].

## Related

- <xref:content/required-and-unique>
- <xref:content/markdown>
