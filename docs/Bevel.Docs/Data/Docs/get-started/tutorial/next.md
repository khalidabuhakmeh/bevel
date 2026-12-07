---
title: Where to go next
description: You built a conference site with Bevel. Here is where to learn more, and a few ideas to make it your own.
order: 8
since: "0.1"
---

You built a whole site: data from YAML and Markdown, references, groups, a page for every item, a calendar feed and a deploy. That is the core of Bevel.

## Make it yours

Try one of these on the Conference site:

- Add a **Rooms** dataset from a JSON file, and make `Room` a reference.
- Add a **Tracks** group with `[GroupBy("Tracks")]` and a page for each track.
- Write a **processor** that computes how long each talk's text takes to read. See <xref:content/groups> and the processors page.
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

## Look at the real thing

- [`samples/Bevel.Conference`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Conference) is this tutorial's finished project.
- [`samples/Bevel.SampleBlog`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.SampleBlog) uses more features: processors, loaders, paging, RSS and search.
- [`samples/Bevel.Ecommerce`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Ecommerce) builds a product catalog with a client-only cart and a demo checkout. See <xref:recipes/ecommerce>.
