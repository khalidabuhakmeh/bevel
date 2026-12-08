---
title: Why Bevel
seoTitle: "Why Bevel: static site generation for .NET developers"
description: Why building pages ahead of time suits .NET developers, and how Bevel keeps the developer experience great.
order: 1
since: "0.1"
---

Static generation is a mindset. You plan how every page gets built before anyone visits, instead of fetching data when a request arrives. This page shows why that is worth it and what it changes for you.

## Plan the whole site up front

Think of it like a strategy game. You know your content. You decide the routes. You work out groups, archives and feeds in advance. Then you press one button and the whole site is built.

A request-time app does that work again for every visitor. A static site does it once. Most pages on a public site change rarely, so building them ahead of time is a basic optimization.

## What your visitors get

- **Speed.** Each page is a finished HTML file. There is nothing to compute when someone opens it.
- **Reliability.** No server code runs per request, so there is less to break under load.
- **Search ranking.** Fast pages with complete HTML are easy for search engines to read.

Enterprise apps often have a captive audience. People must use them. A public site has no such luxury. It wins its audience with performance, search ranking and a great experience.

## What you get

- **Typed data.** Your content files become C# records. Your pages read them with full IntelliSense.
- **Compiler checks.** The build catches mistakes before visitors do.
- **Files you own.** The output is plain HTML. You can host it anywhere.

## The plan for a conference site

Here is what that planning looks like for the conference site you
build in the tutorial. You make every decision before the build runs:

- **Content.** Five speakers in one YAML file. One Markdown file per
  session, each naming its speaker.
- **Pages.** A home page, a schedule, and one page for every session
  and speaker. You know the full list of URLs before anyone visits.
- **Work done ahead of time.** The schedule is grouped by day, and a
  calendar feed lists every session. Bevel computes both once, at
  build time.
- **Checks.** Every session must point at a speaker who exists. If one
  doesn't, the build fails on your machine, not in front of a visitor.

Nothing is left to figure out at request time. That is the whole game.
See <xref:get-started/how-bevel-works> for the code behind each step.

> [!NOTE]
> **Why it works this way.** Bevel does the planning at build time because that is when mistakes are cheapest to fix. Your pages stay ordinary Razor components, so you keep the tools you already know.

## Related

- [Quickstart](/get-started/quickstart/) — Create a site from a template and see it run.
- [Tutorial: Build a conference site](/get-started/tutorial/) — Plan and build the site above, from an empty folder.
- [How Bevel works](/get-started/how-bevel-works/) — Files, typed data, pages and export in one picture.
