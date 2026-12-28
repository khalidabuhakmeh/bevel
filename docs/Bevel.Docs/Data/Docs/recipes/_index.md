---
title: Recipes
description: Copy working setups for a blog, a product catalog, a docs site, tags and archives, search, highlighting, Markdown extensions and components, and a headless CMS.
order: 6
---

Recipes are complete setups you can copy. Each one links to real code in the repository, so what you read is what builds. Starting from nothing? Run `dotnet new bevel-blog` or begin with <xref:get-started/quickstart>.

## Full sites

Walk through complete sample applications built with Bevel:

::: cards
- [Build a blog](xref:recipes/blog){icon=edit_note} — Walk through `samples/Bevel.SampleBlog`: posts, authors, drafts, and feeds.
- [Build a docs site](xref:recipes/docs-site){icon=menu_book} — How this site is built, from Markdown files to hosted pages.
- [Build a product catalog](xref:recipes/ecommerce){icon=category} — Walk through `samples/Bevel.Ecommerce`: Markdown products, search, structured data, and a demo cart.
:::

## Add features

Drop-in patterns you can add to any Bevel site:

::: cards
- [Tags and archives](xref:recipes/tags-and-archives){icon=sell} — Turn front matter into tag, category, and month pages.
- [Search your site](xref:recipes/search-index){icon=search} — A JSON search index, or full-text search with Pagefind.
- [Highlight code](xref:recipes/syntax-highlighting){icon=code} — Use MicroLighter and add your own Razor grammar.
- [Markdown extensions](xref:recipes/markdown-extensions){icon=extension} — Run Markdig in a processor, with alerts and custom containers.
- [Generate API reference pages from XML docs](xref:recipes/xml-api-docs){icon=code} — Parse C# XML documentation comments with a custom loader and render static API pages.
- [Generate static REST API docs from OpenAPI](xref:recipes/openapi-docs){icon=data_object} — Parse an OpenAPI JSON spec with Microsoft.OpenApi and export static API pages.
- [Technical SEO for Bevel sites](xref:recipes/seo){icon=analytics} — Wire canonicals, sitemaps, JSON-LD, social cards, and host redirects.
- [Load content from a headless CMS](xref:recipes/headless-cms){icon=cloud_download} — Fetch Contentful or Sanity content at build time with a data loader.
- [Write a dev tools panel](xref:recipes/write-a-dev-tools-panel){icon=build} — Add your own panel to the dev tools toolbar, page, and JSON API.
- [Social card recipes](xref:extensions/bevel-socialcards/usage#recipes){icon=image} — Cards for a blog, special pages, and your own backgrounds.
- [Embed Razor components in Markdown](xref:extensions/bevel-markdown/markdown-components){icon=deployed_code} — Place live components with a checked, allow-listed tag.
:::
