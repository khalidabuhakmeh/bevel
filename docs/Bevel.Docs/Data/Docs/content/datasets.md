---
title: Datasets
description: Declare a dataset with DataSource, choose a path and an order, and read it from your pages as typed C# data.
order: 1
since: "0.1"
---

A dataset is one named collection of content: a C# record, a path under `Data/`, and a typed property on `ISiteData`.

```csharp title="Data/Authors/Author.cs"
[DataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);
```

## Declare and read a dataset

Follow these three steps to load a file and read it inside any Razor page.

::: steps
### Add the data file
Create `Data/Authors/authors.json`:

```json title="Data/Authors/authors.json"
[
  { "id": "ada", "name": "Ada Okafor" },
  { "id": "sam", "name": "Sam Carter" }
]
```

### Declare the record next to it
Put `Author.cs` in the same folder so `./authors.json` stays short and self-contained. When you run `dotnet build`, Bevel generates `ISiteData`:

```csharp title="Generated (simplified)" nocompile
public partial interface ISiteData
{
    IReadOnlyList<Author> Authors { get; }
}
```

### Read it from a Razor page
Inject `ISiteData` and iterate with full IntelliSense:

```razor title="Pages/AuthorsPage.razor"
@inject ISiteData Data

<ul>
  @foreach (var author in Data.Authors)
  {
    <li>@author.Name</li>
  }
</ul>
```
:::

<Screenshot Src="/img/content/dataset-to-page-light.png" Dark="/img/content/dataset-to-page-dark.png" Alt="Three-panel diagram showing Data/Products Markdown files bound to a C# Widget record marked [DataSource], generating ISiteData.Products for typed injection in a Razor page." Caption="A [DataSource] record turns a Data/ folder into a strongly typed ISiteData collection." />

## Pick a format with the extension

The file extension chooses the parser: `.json`, `.yaml`/`.yml`, `.xml`, `.md`/`.markdown`, `.jsonl`/`.ndjson`, `.env`, or `.ini`. Optional packages add `.csv`, `.tsv`, and `.toml` (<xref:extensions/bevel-formats>).

- A JSON or YAML array becomes `IReadOnlyList<T>`. A root object becomes `T`.
- XML elements bind constructor parameters by attribute or child-element name, ignoring case.
- Add `OrderBy = "Date desc, Title"` to sort any list dataset. An unknown member fails the build.

```csharp title="Data/Site/SiteConfig.cs"
[DataSource("Site", "./site.yaml", LoadOrder = 1)]
public sealed record SiteConfig(string Title, string Description);
```

```csharp title="Data/Navigation/NavItem.cs"
[DataSource("Navigation", "./navigation.xml", Element = "link")]
public sealed record NavItem(
    string Label = "",
    string Href = "/",
    string Location = "header");
```

## Keep each dataset next to its data

Co-locating each record with its content files keeps relative paths (`./`) local to the folder you move or copy:

```tree
Data/
├── Site/
│   ├── SiteConfig.cs
│   └── site.yaml
├── Authors/
│   ├── Author.cs
│   └── authors.json
├── Navigation/
│   ├── NavItem.cs
│   └── navigation.xml
└── Posts/
    ├── BlogPost.cs
    └── getting-started.md
```

## Path patterns

Use any of the path forms below in `[DataSource("Name", "path")]`:

| Pattern | Resolves relative to | Behavior |
| --- | --- | --- |
| `./file.json` | Declaring `.cs` file | Single file. |
| `../shared.yaml` | Declaring `.cs` file | Parent folder file. |
| `Data/Posts/*.md` | Project root | All `.md` files in one folder, sorted by path. |
| `./**/*.md` | Declaring `.cs` file | Recursive search across subfolders (<xref:content/nested-folders>). |

A glob with no matches produces an empty list; a missing directory fails the build. `SourcePath` is filled with the path relative to the wildcard root, using `/` separators, for Markdown and per-file JSON, YAML, or custom-format datasets.

## Load order

Bevel automatically orders datasets based on `[Reference]` and `[DependsOn]`, so referenced datasets always load first. Use `LoadOrder` on `[DataSource]` only to break ties between unrelated datasets (lower runs first). For dependency graph layers and embedded resource internals, see <xref:reference/internals>.

## Related

- <xref:content/markdown>
- <xref:content/json-yaml-xml>
- <xref:content/required-and-unique>
- <xref:content/nested-folders>
