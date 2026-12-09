---
title: Get started
seoTitle: "Get started with Bevel, the .NET static site generator"
description: Install Bevel, create a site in five minutes, build a small conference site, and learn how the pieces fit.
order: 1
since: "0.1"
---

> [!TIP]
> New here? Do the [quickstart](/get-started/quickstart/) first, then [the tutorial](/get-started/tutorial/). It takes about an hour and covers most of what you use every day.

Bevel adds static pages to an ASP.NET Core app. Your pages are Razor components. Your content lives in files under `Data/`. One command turns it all into plain HTML.

## Why static sites for .NET developers

Many .NET apps render every page on the server, on every request. That misses a basic optimization. A page that rarely changes can be built ahead of time.

Bevel puts your visitor first: fast pages and good search ranking. You still get a great developer experience, with Razor, C#, typed data and compiler checks.

Enterprise apps often have a captive audience. A public site does not. It has to win its audience with speed, search ranking and a great experience. Read [why Bevel](/get-started/why-bevel/).

## Pick where to start

::: cards
- [Why Bevel](/get-started/why-bevel/){icon=lightbulb} — Why static sites suit .NET developers, and how Bevel helps.
- [Install](/get-started/install/){icon=download} — What you need and the one command to add Bevel.
- [Quickstart](/get-started/quickstart/){icon=bolt} — A running site in five minutes, from a template or from scratch.
- [How Bevel works](/get-started/how-bevel-works/){icon=account_tree} — Files, build-time data, pages and export, in one picture.
- [Your first site](/get-started/tutorial/){icon=rocket_launch} — Build a conference site with speakers, a schedule and a calendar feed.
:::

> [!NOTE]
> Bevel does not render Markdown. The optional <xref:extensions/bevel-markdown> package does, and the `bevel-blog` template already uses it.
