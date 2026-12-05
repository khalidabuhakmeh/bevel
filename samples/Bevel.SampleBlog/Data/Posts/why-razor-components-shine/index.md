---
title: Why Razor Components Shine Without HttpContext
date: 2026-11-22
authorId: ada
summary: Why .razor components rendered with HtmlRenderer suit offline builds better than .cshtml views.
tags:
  - razor
  - architecture
category: Architecture
featured: false
---
Classic `.cshtml` views are built around `HttpContext`, `ActionContext`, and `ViewData`. To render one outside an HTTP request, you have to mock half of MVC just to get a string of HTML.

## Components take parameters, not a request

Razor components (`.razor`) rendered with `HtmlRenderer` work the other way around:

| Aspect | `.cshtml` Views | `.razor` Components |
| :--- | :--- | :--- |
| Request coupling | Requires `HttpContext` | Zero HTTP dependency |
| Parameters | `ViewData` + `@model` | Typed `[Parameter]` properties |
| Composition | Partials & `ViewComponent` | Nested components & `RenderFragment` |
| Head metadata | `@section Scripts` | `SectionOutlet` / `SectionContent` |

`HtmlRenderer` needs only an `IServiceProvider` and an `ILoggerFactory`. A page component renders the same way in an integration test, in the export command, and in a live Kestrel request.

From the `Data/` folder to finished HTML, every step is plain C#, and the same pages serve live and export as static files:

![Diagram: files under Data/ go through a build-time data step into a typed ISiteData. Razor pages mapped with MapStatic read it and render live while developing or as static files on export.](how-it-works.svg)

## Links come from routes

Routes live only where you map the page, like any Minimal API endpoint: `app.MapStatic<PostPage>("/posts/{Slug}", (ISiteData d) => d.Posts)`. Inject `ISiteLinks` and call `Links.To(post)` or `Links.To<PostPage>(new { Slug = "hello" })`. Bevel builds the URL from the registered mapping. An unknown page throws, so a broken internal link fails the export instead of shipping.

The whole idea fits on one card: a page like the one below goes in, and plain HTML comes out.

![Bevel project card: a HomePage.razor component that loops over Data.Posts, with the line "build ok" pointing to the exported wwwroot/index.html.](razor-in-html-out.png)
