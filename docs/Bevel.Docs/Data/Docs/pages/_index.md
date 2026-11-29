---
title: Pages and routing
description: Map Razor components to routes, render one page per item, link between pages, and publish sitemaps, feeds and images.
order: 3
since: "0.1"
---

You write routes in `Program.cs` with `MapStatic`. Bevel renders each route to a file when you export. Your Razor components are the pages.

<<< @/samples/Bevel.Conference/Program.cs#session-route

Pick the task you need:

::: cards
- [Map a static page](xref:pages/map-static){icon=route} — Map one component to one route.
- [Render one page per item](xref:pages/page-per-item){icon=article} — Use a route token and an items delegate.
- [Split a list into pages](xref:pages/paging){icon=view_list} — Page a list with `MapStaticPaged`.
- [Share a layout](xref:pages/layouts){icon=web} — Wrap pages in one layout component.
- [Link between pages](xref:pages/links){icon=link} — Build URLs with `ISiteLinks`.
- [Add images next to content](xref:pages/images){icon=image} — Serve and export asset folders.
- [RSS, sitemaps and other files](xref:pages/other-files){icon=rss_feed} — Export XML, JSON, text and calendar files.
- [Read route metadata](xref:pages/route-metadata){icon=list} — List every route Bevel knows.
:::
