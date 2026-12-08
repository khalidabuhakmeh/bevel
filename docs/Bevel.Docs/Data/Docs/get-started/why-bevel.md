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

## Real examples

The conference sample groups its schedule by day. You declare that once on the record, and Bevel computes the days at build time. See <xref:content/groups>.

<<< @/samples/Bevel.Conference/Data/Sessions/Session.cs#schedule-group

A session also points at its speaker by id. If that speaker does not exist, the build fails. You hear about it on your machine, not from a visitor. See <xref:content/references>.

> [!NOTE]
> **Why it works this way.** Bevel does the planning at build time because that is when mistakes are cheapest to fix. Your pages stay ordinary Razor components, so you keep the tools you already know.

## Next

- [Quickstart](/get-started/quickstart/) — Create a site from a template and see it run.
- [Your first site](/get-started/tutorial/) — Build a conference site from an empty folder.
- [How Bevel works](/get-started/how-bevel-works/) — Files, typed data, pages and export in one picture.
