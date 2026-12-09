---
title: Content and data
description: Load Markdown, JSON, YAML and XML into typed C# data, then shape it with processors, references and groups.
order: 2
since: "0.1"
---

Most of your content starts as files under `Data/`. These pages cover how to turn those files into typed records, in the order you will need them. For data that does not come from a file, such as an API or a database, see <xref:content/loaders>.


```csharp
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug,
    string Title,
    DateOnly Date,
    string RawMarkdown);
```

You declare a record. Bevel reads your files during `dotnet build` and gives your pages typed data. Read these pages top to bottom.

::: cards
- [Datasets](/content/datasets/){icon=database} — Declare a record, point it at files, pick an order.
- [Markdown](/content/markdown/){icon=description} — Bind front matter and the raw body.
- [JSON, YAML, XML](/content/json-yaml-xml/){icon=data_object} — The same record, three more formats.
- [JSON Lines, .env and INI](/content/more-formats/){icon=data_object} — Three more built-in formats, no package needed.
- [Nested folders](/content/nested-folders/){icon=folder_open} — Read Markdown from folders below a root.
- [Required values and Unique](/content/required-and-unique/){icon=rule} — Catch missing values and duplicate slugs.
- [References](/content/references/){icon=link} — Link an item to an item in another dataset.
- [Groups](/content/groups/){icon=category} — Tags, categories and archives without code.
- [Processors](/content/processors/){icon=settings} — Compute values and check content at build time.
- [Drafts](/content/drafts/){icon=visibility_off} — Remove items from the data.
- [Build environment](/content/build-environment/){icon=deployed_code} — Which environment build-time code runs in.
- [Build information](/content/build-info/){icon=info} — Show the version, commit and CI run in your pages.
- [Custom formats](/content/custom-formats/){icon=extension} — Read TOML, CSV or any text format with a small reader.
- [Loaders](/content/loaders/){icon=cloud_download} — Load data that does not come from a file.
:::
