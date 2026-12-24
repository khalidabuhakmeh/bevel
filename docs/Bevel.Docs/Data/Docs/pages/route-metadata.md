---
title: Read route metadata
description: List every route Bevel maps with BevelEndpointRegistry, for example to build a custom sitemap or check links.
order: 8
since: "0.1"
---

When you need a custom manifest, sitemap, or link check, ask `BevelEndpointRegistry` which routes exist instead of maintaining a second list.

```csharp title="Program.cs"
app.MapStatic("/routes.json", async (
    BevelEndpointRegistry registry,
    ISiteLinks links,
    IServiceProvider sp) =>
{
    var routes = await registry.GetRoutesAsync(sp);
    var pages = routes
        .Where(r => r is { IsPage: true, IsExported: true }
                    && r.Path != "/404.html")
        .Select(r => links.AbsoluteUrl(links.Route(r.Path)));
    return BevelResults.Json(pages);
});
```

> [!TIP]
> For a standard XML sitemap, use `app.MapSitemap()` (<xref:pages/other-files>). Use `BevelEndpointRegistry` when you need your own format.

## What a route holds

`GetRoutesAsync(IServiceProvider, CancellationToken = default)` returns `IReadOnlyList<BevelRouteInfo>`, one entry per logical route (`.html`/`index.html` aliases are omitted, and a paged root route appears once):

| Member | Type | Meaning |
| --- | --- | --- |
| `Path` | `string` | Route-relative path without `PathBase`. |
| `IsPage` | `bool` | `true` for `MapStatic<TPage>` and `MapStaticPaged` (including `/404.html`). |
| `ContentType` | `string?` | `text/html` for pages; inferred from extension for handlers. |
| `IsExported` | `bool` | `false` when marked with `ExcludeFromStaticExport()`. |
| `PageType` | `Type?` | Razor component type for page routes. |
| `ItemType` | `Type?` | Item type for per-item routes. |
| `Item` | `object?` | Mapped item instance (or `null` for single pages). |

`GetAllRoutesAsync` returns only the `string` paths of exported routes when you do not need full metadata.

## Sample output

On a small blog site, `GetRoutesAsync` returns entries like these:

| `Path` | `IsPage` | `ContentType` | `IsExported` | `ItemType` |
| --- | --- | --- | --- | --- |
| `/` | `true` | `text/html` | `true` | `BevelPagedResult<BlogPost>` |
| `/posts/hello` | `true` | `text/html` | `true` | `BlogPost` |
| `/404.html` | `true` | `text/html` | `true` | `null` |
| `/rss.xml` | `false` | `application/xml` | `true` | `null` |
| `/admin` | `true` | `text/html` | `false` | `null` |

## Related

- <xref:pages/other-files>
- <xref:deploy/authorization>
