---
title: Map a static page
description: Map one Razor component to one route with MapStatic, and learn which conventions apply to every Bevel route.
order: 1
since: "0.1"
---

`MapStatic` is how a Razor component becomes a page. You call it once per route in `Program.cs`.

```csharp title="Program.cs"
var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();

var app = builder.Build();
app.UseStaticFiles();

app.MapStatic<HomePage>("/");
app.MapStatic<SchedulePage>("/schedule");

app.Run();
```

Each call maps one Razor component to one route. On export, `/` becomes `index.html` and `/schedule` becomes `schedule/index.html`. The conference sample maps its schedule like this:

<<< @/samples/Bevel.Conference/Program.cs#schedule-route title="Program.cs"

::: steps
### Write the page
Create a Razor component. Use `@inject` to read `ISiteData`, your typed data.

```razor title="Pages/SchedulePage.razor"
@inject ISiteData Data

<h1>Schedule</h1>
```

```tree
Program.cs
Pages/
├── HomePage.razor
└── SchedulePage.razor
```

### Map it
Map the component in `Program.cs`, after `builder.Build()`, using the `MapStatic` call at the top of this page.

### Export
Render every mapped page to plain HTML files:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```
:::

<Screenshot Src="/img/pages/routes-to-files-light.png" Dark="/img/pages/routes-to-files-dark.png" Alt="Mapping diagram showing MapStatic routes in Program.cs and their corresponding output files under dist/, contrasting clean folder/index.html URLs with exact filenames like 404.html and feed.xml." Caption="Each MapStatic route produces either a folder/index.html clean URL or an exact file." />

## Routes live in one place

You declare routes only in `MapStatic` calls so `ISiteLinks`, sitemaps, and static export share a single source of truth. A page that declares `@page "/x"` is rejected. See <xref:pages/links>. This docs site keeps all of its routes in one file:

<<< @/docs/Bevel.Docs/DocsRoutes.cs#pages-docs-routes title="DocsRoutes.cs"

## Route builders apply to every Bevel route

Every `MapStatic*` call returns a `RouteHandlerBuilder`. ASP.NET Core endpoint modifiers (conventions such as `RequireAuthorization` or `CacheOutput`) apply to all endpoints the call creates: the main route, the `.html` or `index.html` alias, and the first-page route of a paged mapping. `WithName` names the main route only.

```csharp title="Program.cs" nocompile
app.MapStatic<AdminPage>("/admin/{Id}", (ISiteData d) => d.Reports)
   .RequireAuthorization("Editors");
```

That route stops the export, because a static file cannot check who is asking. See <xref:deploy/authorization>.

## Group routes under a prefix

Group prefixes are part of the route. This serves, exports and links `/blog/posts/x`:

```csharp title="Program.cs" nocompile
var blog = app.MapGroup("/blog");
blog.MapStatic<PostPage>("/posts/{Slug}", (ISiteData d) => d.Posts);
```

A prefix with route parameters cannot be exported.

## Status-code pages

Place `UseStatusCodePagesWithReExecute` before `MapStatic` (after `UseStaticFiles`), then map your `/404.html` page so Bevel exports it and preserves the 404 status code during live requests:

<<< @/samples/Bevel.SampleBlog/Program.cs#pages-status-codes title="Program.cs"

<<< @/docs/Bevel.Docs/DocsRoutes.cs#pages-not-found title="DocsRoutes.cs"

A minimal `NotFoundPage.razor` uses the same layout as every other page:

```razor title="Pages/NotFoundPage.razor"
@layout MainLayout

<h1>Page not found</h1>
<p>Nothing exists at this address.</p>
```

## Related

- <xref:pages/page-per-item>
- <xref:pages/layouts>
- <xref:deploy/exporting>
