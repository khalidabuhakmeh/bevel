---
title: Content and data
description: Load Markdown, JSON, YAML and XML into typed C# data, then shape it with processors, references and groups.
order: 2
since: "0.1"
---

Most of your content starts as files under `Data/`. You declare a C# record, and Bevel turns those files into typed data during `dotnet build`. For APIs or databases, see <xref:content/loaders>.

```csharp title="Data/Posts/BlogPost.cs"
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug,
    string Title,
    DateOnly Date,
    string RawMarkdown);
```

## Core content and formats

Start here to declare datasets and pick the file format that fits each collection.


<Screenshot Src="/img/content/dataset-to-page-light.png" Dark="/img/content/dataset-to-page-dark.png" Alt="Three-panel diagram showing Data/Products Markdown files bound to a C# Widget record marked [DataSource], generating ISiteData.Products for typed injection in a Razor page." Caption="Content files under Data/ compile into strongly typed ISiteData collections." />

::: cards
- [Datasets](xref:content/datasets){icon=database} — Declare a record, point it at files, pick an order.
- [Markdown](xref:content/markdown){icon=description} — Bind front matter and the raw body.
- [JSON, YAML, XML](xref:content/json-yaml-xml){icon=data_object} — The same record across three structured formats.
- [JSON Lines, .env and INI](xref:content/more-formats){icon=data_object} — Three more built-in formats with no extra package.
- [Nested folders](xref:content/nested-folders){icon=folder_open} — Read Markdown from subfolders with `**`.
:::

## Validation and relationships

Catch bad data at build time, link datasets together, and generate tag or archive collections.

::: cards
- [Required values and Unique](xref:content/required-and-unique){icon=rule} — Catch missing values and duplicate slugs.
- [References](xref:content/references){icon=link} — Link an item to an item in another dataset.
- [Groups](xref:content/groups){icon=category} — Tags, categories, and archives without manual loops.
- [Drafts](xref:content/drafts){icon=visibility_off} — Hide unfinished items from production builds.
:::

## Pipeline and extensibility

Transform data at build time, control the build environment, or teach Bevel new sources and formats.

::: cards
- [Processors](xref:content/processors){icon=settings} — Compute values and check content at build time.
- [Build environment](xref:content/build-environment){icon=deployed_code} — Control which environment build-time code runs in.
- [Build information](xref:content/build-info){icon=info} — Show the version, commit, and CI run in your pages.
- [Custom formats](xref:content/custom-formats){icon=extension} — Read any text format with a small reader.
- [Loaders](xref:content/loaders){icon=cloud_download} — Load data from APIs, databases, or other datasets.
:::
