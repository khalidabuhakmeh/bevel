---
title: Where to go next
seoTitle: "Next steps after the Bevel conference tutorial"
description: You built a conference site with Bevel. Here is where to learn more, and a few ideas to make it your own.
order: 8
since: "0.1"
---

You built a whole site: data from YAML and Markdown, references, groups, a page for every item, a calendar feed and a deploy. Those pieces form the core of Bevel.

## Make the conference site yours

Try one of these on the Conference site:

- Add a **Rooms** dataset from a JSON file, and make `Room` a reference.
- Add a **Tracks** group with `[GroupBy("Tracks")]` and a page for each track.
- Write a **processor** that computes how long each talk's text takes to read. See <xref:content/processors>.
- Drop a Razor component into Markdown. The finished sample's closing panel does this with `SpeakerCard`. See <xref:extensions/bevel-markdown/markdown-components>.
- Add a sitemap and a `robots.txt` so search engines find your pages.
- Build a different site with the same shapes: a recipe book, a record collection, a conference you actually run.

## Keep learning

Core guides that expand on what you just built:

::: cards
- [Datasets](xref:content/datasets){icon=database} — Every format and option for loading content.
- [Groups](xref:content/groups){icon=category} — Tags, categories, archives and your own groupers.
- [Links between pages](xref:pages/links){icon=link} — `Links.To`, `Links.Route` and `Links.Asset`.
- [Mapping pages](xref:pages/map-static){icon=route} — Routes, tokens and handlers.
- [Deploy](xref:deploy){icon=publish} — Exports, sub-paths and hosting.
- [How Bevel works](xref:get-started/how-bevel-works){icon=account_tree} — The picture behind what you just built.
:::

## Popular extensions

Optional packages that add features with a few lines of setup. Browse the full catalog on <xref:extensions>.

::: cards
- [Bevel.Markdown](xref:extensions/bevel-markdown){icon=article} — Render Markdown, build tables of contents, and compute excerpts.
- [Bevel.Images](xref:extensions/bevel-images){icon=image} — Generate responsive WebP variants with a drop-in component.
- [Bevel.SocialCards](xref:extensions/bevel-socialcards){icon=sell} — Draw an Open Graph image for every page at export time.
- [Bevel.Pagefind](xref:extensions/bevel-pagefind){icon=search} — Add client-side full-text search to your static site.
:::

## Explore the sample sites

All 14 sample projects live in the repository and build straight from source with `dotnet run --project samples/<name>`:

::: cards
- [Bevel Conf](xref:get-started/tutorial){icon=event} — This tutorial's finished project with speakers, schedule, and calendar feed.
- [Bevel Dispatch](xref:recipes/blog){icon=article} — A blog with Markdown posts, tags, and a CSV release table.
- [Bevel & Bottle](xref:recipes/ecommerce){icon=category} — A demo shop with products, collections, and per-item pages.
- [OpenAPI docs](xref:recipes/openapi-docs){icon=data_object} — A static REST API reference built from `openapi.json`.
:::

Browse screenshots and source links for all 14 sites in the [Sample sites gallery](xref:community/samples), or explore [`samples/`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples) and the [Recipes index](xref:recipes).
