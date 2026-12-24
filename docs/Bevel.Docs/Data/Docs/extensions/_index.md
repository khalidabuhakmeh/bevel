---
title: Extensions
description: Optional packages released alongside Bevel that help you get up and running faster. None are required.
order: 5
since: "0.4"
---

Extensions are optional packages released alongside Bevel. They give you a faster start on common jobs, such as
rendering Markdown. Core Bevel works the same without them, and you can always bring your own tools instead. Packages
can also add panels to the Development-only dev tools (<xref:help/dev-tools>).

## Content, data formats, and git

Add Markdown rendering, structured file formats, or commit-history metadata:

::: cards
- [Bevel.Markdown](xref:extensions/bevel-markdown){icon=article} — Render Markdown, build a table of contents, and compute excerpts and reading time.
- [Bevel.Formats](xref:extensions/bevel-formats){icon=extension} — Add CSV, TSV, and TOML with one call.
- [Bevel.Csv](xref:extensions/bevel-csv){icon=database} — Read CSV and TSV files as lists of typed records.
- [Bevel.Toml](xref:extensions/bevel-toml){icon=data_object} — Read TOML files as typed records.
- [Bevel.Git](xref:extensions/bevel-git){icon=history} — Add created and modified dates, commit SHA, and contributors from git history.
:::

## Assets, SEO, and feeds

Optimize images, generate Open Graph images, publish feeds, and emit validated JSON-LD:

::: cards
- [Bevel.Images](xref:extensions/bevel-images){icon=image} — Turn images into responsive WebP variants with a drop-in component.
- [Bevel.SocialCards](xref:extensions/bevel-socialcards){icon=dashboard_customize} — Draw a social card (Open Graph image) for every page.
- [Bevel.StructuredData](xref:extensions/bevel-structureddata){icon=account_tree} — Add safe schema.org JSON-LD with typed nodes and an export check.
- [Bevel.Feeds](xref:extensions/bevel-feeds){icon=rss_feed} — Publish RSS, Atom, and JSON Feed from your site data.
:::

## Search, optimization, and authoring

Add client-side search, minify exported assets, or edit source data from the browser:

::: cards
- [Bevel.Pagefind](xref:extensions/bevel-pagefind){icon=search} — Add full-text search with a verified Pagefind index and a drop-in component.
- [Bevel.Minify](xref:extensions/bevel-minify){icon=code} — Minify HTML, CSS, and JavaScript at export time and in Production.
- [Bevel.Editor](xref:extensions/bevel-editor){icon=edit_note} — Highlight data-backed Razor regions from the dev toolbar and edit source files locally.
:::
