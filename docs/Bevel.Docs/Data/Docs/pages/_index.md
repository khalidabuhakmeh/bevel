---
title: Pages and routing
description: Map Razor components to routes, render one page per item, link between pages, and publish sitemaps, feeds and images.
order: 3
since: "0.1"
---

You write routes in `Program.cs` with `MapStatic`. Bevel serves them live while you develop and renders each route to a file when you export.

<<< @/samples/Bevel.Conference/Program.cs#session-route

For a single static page without items, map it with `app.MapStatic<HomePage>("/")`. Pick the task you need:


<Screenshot Src="/img/pages/routes-to-files-light.png" Dark="/img/pages/routes-to-files-dark.png" Alt="Mapping diagram showing MapStatic routes in Program.cs mapped to clean folder/index.html files and exact filenames inside dist/." Caption="Every MapStatic call writes a clean URL folder or an exact output file inside dist/." />

::: cards
- [Map a static page](xref:pages/map-static){icon=route} — Map one component to one route.
- [Share a layout](xref:pages/layouts){icon=web} — Wrap pages in one layout component.
- [Render one page per item](xref:pages/page-per-item){icon=article} — Use a route token and an items delegate.
- [Link between pages](xref:pages/links){icon=link} — Build URLs with `ISiteLinks`.
- [Split a list into pages](xref:pages/paging){icon=view_list} — Page a list with `MapStaticPaged`.
- [Add images next to content](xref:pages/images){icon=image} — Serve and export asset folders.
- [RSS, sitemaps and other files](xref:pages/other-files){icon=rss_feed} — Export XML, JSON, text and calendar files.
- [Read route metadata](xref:pages/route-metadata){icon=list} — List every route Bevel knows.
:::
