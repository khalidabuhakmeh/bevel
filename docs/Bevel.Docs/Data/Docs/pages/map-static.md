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

```text title="Project layout"
Program.cs
Pages/
  HomePage.razor
  SchedulePage.razor
```

### Map it
Map the component in `Program.cs`, after `builder.Build()`, as shown above.

### Export
Run `dotnet run -- --bevel-build`. Bevel renders every mapped page into plain files.
:::

## Routes live in one place

You declare routes only in `MapStatic` calls. A page that declares `@page "/x"` is rejected. Your data has no routes either. Bevel builds links from these mappings at runtime. See <xref:pages/links>. This docs site keeps all of its routes in one file:

<<< @/docs/Bevel.Docs/DocsRoutes.cs#pages-docs-routes title="DocsRoutes.cs"

## Conventions apply to every Bevel route

Every `MapStatic*` call returns a `RouteHandlerBuilder`. Conventions you add apply to all endpoints the call creates: the main route, the `.html` or `index.html` alias, and the first-page route of a paged mapping. `WithName` names the main route only.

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

Map a 404 page and re-execute it for unknown URLs:

<<< @/samples/Bevel.SampleBlog/Program.cs#pages-status-codes title="Program.cs"

<<< @/docs/Bevel.Docs/DocsRoutes.cs#pages-not-found title="DocsRoutes.cs"

The page renders and keeps the original status code.

> [!NOTE]
> **Why it works this way.** Bevel routes are Minimal API endpoints. Your live app and your exported site use the same mappings, so what you preview is what you publish.

## Related

- <xref:pages/page-per-item>
- <xref:pages/layouts>
- <xref:deploy/exporting>
