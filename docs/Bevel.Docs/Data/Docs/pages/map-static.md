---
title: Map a static page
description: Map one Razor component to one route with MapStatic, and learn which conventions apply to every Bevel route.
order: 1
since: "0.1"
---

```csharp title="Program.cs"
app.MapStatic<HomePage>("/");
app.MapStatic<SchedulePage>("/schedule");
```

Each call maps one Razor component to one route. On export, `/` becomes `index.html` and `/schedule` becomes `schedule/index.html`.

<<< @/samples/Bevel.Conference/Program.cs#schedule-route

::: steps
### Write the page
Create a Razor component. Use `@inject` to read `ISiteData`, your typed data.

```razor title="Pages/SchedulePage.razor"
@inject ISiteData Data

<h1>Schedule</h1>
```

### Map it
Call `MapStatic<TPage>(route)` in `Program.cs`, after `builder.Build()`.

### Export
Run `dotnet run -- --bevel-build`. Bevel renders every mapped page into plain files.
:::

## Routes live in one place

You declare routes only in `MapStatic` calls. A page that declares `@page "/x"` is rejected. Your data has no routes either. Bevel builds links from these mappings at runtime. See <xref:pages/links>.

## Conventions apply to every Bevel route

Every `MapStatic*` call returns a `RouteHandlerBuilder`. Conventions you add apply to all endpoints the call creates: the main route, the `.html` or `index.html` alias, and the first-page route of a paged mapping. `WithName` names the main route only.

```csharp
app.MapStatic<AdminPage>("/admin/{Id}", (ISiteData d) => d.Reports)
   .RequireAuthorization("Editors");
```

That route stops the export, because a static file cannot check who is asking. See <xref:deploy/authorization>.

## Group routes under a prefix

Group prefixes are part of the route. This serves, exports and links `/blog/posts/x`:

```csharp
app.MapGroup("/blog")
    .MapStatic<PostPage>("/posts/{Slug}", (ISiteData d) => d.Posts);
```

A prefix with route parameters cannot be exported.

## Status-code pages

Map a 404 page and re-execute it for unknown URLs:

```csharp
app.UseStatusCodePagesWithReExecute("/404.html");
app.MapStatic<NotFoundPage>("/404.html");
```

The page renders and keeps the original status code.

> [!NOTE]
> **Why it works this way.** Bevel routes are Minimal API endpoints. Your live app and your exported site use the same mappings, so what you preview is what you publish.

## Related

- <xref:pages/page-per-item>
- <xref:pages/layouts>
- <xref:deploy/exporting>
