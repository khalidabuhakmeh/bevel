---
title: Where to go next
seoTitle: "Next steps after the Bevel conference tutorial"
description: You built a conference site with Bevel. Here is where to learn more, and a few ideas to make it your own.
order: 8
since: "0.1"
---

You built a whole site: data from YAML and Markdown, references, groups, a page for every item, a calendar feed and a deploy. That is the core of Bevel.

## Make the conference site yours

Try one of these on the Conference site:

- Add a **Rooms** dataset from a JSON file, and make `Room` a reference.
- Add a **Tracks** group with `[GroupBy("Tracks")]` and a page for each track.
- Write a **processor** that computes how long each talk's text takes to read. See <xref:content/processors>.
- Drop a Razor component into Markdown. The finished sample's closing panel does this with `SpeakerCard`. See [Markdown components](/extensions/bevel-markdown/markdown-components/).
- Add a sitemap and a `robots.txt` so search engines find your pages.
- Build a different site with the same shapes: a recipe book, a record collection, a conference you actually run.

## Keep learning

::: cards
- [Datasets](/content/datasets/){icon=database} — Every format and option for loading content.
- [Groups](/content/groups/){icon=category} — Tags, categories, archives and your own groupers.
- [Links between pages](/pages/links/){icon=link} — `Links.To`, `Links.Route` and `Links.Asset`.
- [Mapping pages](/pages/map-static/){icon=route} — Routes, tokens and handlers.
- [Deploy](/deploy/){icon=publish} — Exports, sub-paths and hosting.
- [How Bevel works](/get-started/how-bevel-works/){icon=account_tree} — The picture behind what you just built.
:::

## Extensions

Optional packages that save you work. None are required.

::: cards
- [Bevel.Markdown](/extensions/bevel-markdown/){icon=article} — Render Markdown, build a table of contents and compute excerpts and reading time.
- [Bevel.Images](/extensions/bevel-images/){icon=image} — Turn images into responsive WebP variants with a drop-in component.
- [Bevel.SocialCards](/extensions/bevel-socialcards/){icon=image} — Draw a social card (Open Graph image) for every page.
- [Bevel.Pagefind](/extensions/bevel-pagefind/){icon=search} — Add full-text search to your static site.
- [Bevel.StructuredData](/extensions/bevel-structureddata/){icon=account_tree} — Add safe schema.org JSON-LD with typed nodes.
- [Bevel.Formats](/extensions/bevel-formats/){icon=extension} — Add CSV, TSV and TOML with one call.
- [Bevel.Csv](/extensions/bevel-csv/){icon=database} — Read CSV and TSV files as lists of typed records.
- [Bevel.Toml](/extensions/bevel-toml/){icon=data_object} — Read TOML files as typed records.
:::

## Look at the real thing

::: showcase
- [Bevel Conf](/get-started/tutorial/){img=conference-home-thumb} — This tutorial's finished project: speakers, a schedule and a calendar feed.
- [Bevel Dispatch](/recipes/blog/){img=blog-home-thumb} — A blog with Markdown posts, tags and a release table loaded from CSV.
- [Bevel & Bottle](/recipes/ecommerce/){img=ecommerce-home-thumb} — A small shop with products, collections and a page for every item.
:::

The code is in the repo: [`samples/Bevel.Conference`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Conference), [`samples/Bevel.SampleBlog`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.SampleBlog) (processors, loaders, paging, RSS and search) and [`samples/Bevel.Ecommerce`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Ecommerce) (a client-only cart and demo checkout, see <xref:recipes/ecommerce>).
