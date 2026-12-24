---
title: JSON, YAML and XML
description: Load lists and single objects from JSON, YAML or XML files into the same kind of typed record.
order: 3
since: "0.1"
---

Use JSON, YAML, or XML for structured data such as authors, site settings, and navigation menus. The same record shape works with all three, and every format is strict: a missing value without a default fails the build (<xref:content/required-and-unique>).

```csharp title="Data/Authors/Author.cs"
[DataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);
```

Both JSON and YAML support single objects (`T`) and lists (`IReadOnlyList<T>`): a root object produces `T`, while a root array or list produces `IReadOnlyList<T>`. For `.jsonl`, `.env`, and `.ini`, see <xref:content/more-formats>; for CSV, TSV, and TOML, see <xref:extensions/bevel-formats>.

::: tabs
### JSON
A root array gives `IReadOnlyList<Author>`; a root object gives a single `Author`.

```json title="Data/Authors/authors.json"
[
  { "id": "khalid", "name": "Khalid Abuhakmeh" },
  { "id": "ada", "name": "Ada Sterling" }
]
```

```csharp title="Data/Authors/Author.cs"
[DataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);
```

### YAML
A root mapping gives a single `SiteConfig`; a root sequence (`- ...`) gives a list. Both `.yaml` and `.yml` work.

```yaml title="Data/Site/site.yaml"
title: The Bevel Dispatch
description: Essays on ASP.NET Core.
```

```csharp title="Data/Site/SiteConfig.cs"
[DataSource("Site", "./site.yaml")]
public sealed record SiteConfig(string Title, string Description);
```

### XML
Name the repeating element with `Element`. Bevel binds constructor parameters from either attributes or child elements, ignoring case.

```xml title="Data/Navigation/navigation.xml"
<navigation>
    <link label="Journal" href="/" location="header" />
    <link href="/sitemap.xml" location="footer">
        <label>Sitemap</label>
    </link>
</navigation>
```

```csharp title="Data/Navigation/NavItem.cs"
[DataSource("Navigation", "./navigation.xml", Element = "link")]
public sealed record NavItem(
    string Label,
    string Href,
    string Location = "header");
```
:::

## Read a dataset in a page

Inject `ISiteData` to access single objects as `T` and collections as `IReadOnlyList<T>`:

```razor title="Components/Header.razor"
@inject ISiteData Data

<h1>@Data.Site.Title</h1>
<nav>
  @foreach (var link in Data.Navigation)
  {
    <a href="@link.Href">@link.Label</a>
  }
</nav>
```

## Related

- <xref:content/datasets>
- <xref:content/required-and-unique>
- <xref:content/more-formats>
- <xref:content/custom-formats>
