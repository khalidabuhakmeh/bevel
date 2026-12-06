---
title: JSON, YAML and XML
description: Load lists and single objects from JSON, YAML or XML files into the same kind of typed record.
order: 3
since: "0.1"
---

Use these formats for structured data that is not prose: authors, site settings, product lists. The same record reads all three.


```csharp
[DataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);
```

Pick the format with the file extension. Bevel also reads JSON Lines, `.env` and INI (<xref:content/more-formats>), and the optional packages add CSV, TSV and TOML (<xref:extensions/bevel-formats>). For any other format, teach Bevel with a small reader (<xref:content/custom-formats>). The record stays the same. Every format is strict: a missing value without a default fails the build (see <xref:content/required-and-unique>).

::: tabs
### JSON
A root array gives `IReadOnlyList<Author>`.

```json title="Data/Authors/authors.json"
[
  { "id": "khalid", "name": "Khalid Abuhakmeh" },
  { "id": "ada", "name": "Ada Sterling" }
]
```

```csharp
[DataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);
```

### YAML
A root object gives a single `T`. Use `.yaml` or `.yml`.

```yaml title="Data/Site/site.yaml"
title: The Bevel Dispatch
description: Essays on ASP.NET Core.
```

```csharp
[DataSource("Site", "./site.yaml")]
public sealed record SiteConfig(string Title, string Description);
```

### XML
Name the repeating element with `Element`. Bevel binds constructor parameters by attribute or child-element name, ignoring case.

```xml title="Data/Navigation/navigation.xml"
<navigation>
    <link label="Journal" href="/" location="header" />
    <link label="Sitemap" href="/sitemap.xml" location="footer" />
</navigation>
```

```csharp
[DataSource("Navigation", "./navigation.xml", Element = "link")]
public sealed record NavItem(
    string Label,
    string Href,
    string Location = "header");
```
:::

## Read it in a page

```razor title="Components/Header.razor"
@inject ISiteData Data

@foreach (var link in Data.Navigation)
{
    <a href="@link.Href">@link.Label</a>
}
<h1>@Data.Site.Title</h1>
```

Single objects (`Site`) are `T`. Lists are `IReadOnlyList<T>`.

## Related

- <xref:content/datasets>
- <xref:content/required-and-unique>
- <xref:content/custom-formats>
