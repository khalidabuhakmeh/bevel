---
title: Authorization and exports
description: Why a route that requires authorization stops the export, and how to exclude it, publish it anyway, or allow anonymous access.
order: 6
since: "0.1"
---

If a mapped route needs sign-in, Bevel refuses to export it, because a static file cannot check a user. Choose here whether to serve it live only, publish it anyway, or allow anonymous access.


```csharp title="Program.cs"
app.MapStatic<AdminPage>("/admin", (ISiteData d) => d.Reports)
   .RequireAuthorization()
   .ExcludeFromStaticExport();   // served live only
```

Conventions such as `RequireAuthorization()` apply to the live app. They cannot travel with a static file. If a mapped route requires authorization, the export stops and lists the route:

```text
Static export refused: 1 route(s) require authorization on the live app, and static files cannot enforce it:
  - /admin/{Id}
Nothing was written.
```

The command exits with code `1` and leaves your output directory untouched.

## Pick one fix

| Call | Effect |
| --- | --- |
| `.ExcludeFromStaticExport()` | Not exported. Still served live. |
| `.AllowStaticExport()` | Exported anyway, so the file is public. |
| `.AllowAnonymous()` | The route is public. Nothing to protect. |

```csharp title="Program.cs" nocompile
// Live only (not written to disk)
app.MapStatic<AdminPage>("/admin", (ISiteData d) => d.Reports)
    .RequireAuthorization()
    .ExcludeFromStaticExport();

// Exported anyway (public static file)
app.MapStatic<PrivatePage>("/members", (ISiteData d) => d.Pages)
    .RequireAuthorization()
    .AllowStaticExport();

// Draft excluded from export
app.MapStatic<DraftPage>("/draft")
    .ExcludeFromStaticExport();
```

You can set these on a single endpoint or on a `MapGroup`.

## What an excluded route means

- Bevel leaves excluded routes out of `BevelEndpointRegistry.GetAllRoutesAsync`. `GetRoutesAsync` lists them with `IsExported = false`.
- Linking to an excluded route from an exported page fails the export. Static pages cannot point at a page that is not in the site.
- In your app, excluded routes always run live, in every environment.
- The sitemap built by `MapSitemap` skips excluded routes.

Conventions apply to all endpoints a `MapStatic*` call creates: the main route, the `.html` or `index.html` alias, and the paged first-page route.

> [!WARNING]
> `AllowStaticExport()` writes a file anyone can read. Use it only for content you are happy to publish.

## Static files in `wwwroot`

<Since Version="0.3" />

A route like `/{Section}/{Slug}` can match the URL of a file in `wwwroot`, such as `/css/site.css`. Bevel decides which one wins:

| Route type | Access guard? | File in `wwwroot`? | Winner |
| --- | --- | --- | --- |
| Parameter route (`/{Section}/{Slug}`) | Yes (auth, filter, CORS, rate limit) | Yes | **Guarded route** (hides the file) |
| Parameter route (`/{Section}/{Slug}`) | No | Yes | **`wwwroot` static file** |
| Literal route (`/rss.xml`) | Yes or No | Yes | **Literal route** (always hides the file) |

> [!WARNING]
> Bevel only detects guards it can see in endpoint metadata. A custom middleware that checks your own endpoint metadata is not detected. The route then counts as unguarded, and a same-URL file in `wwwroot` is served without your check. Protect such files another way, or avoid files at URLs that a guarded route could match.

## Related

- <xref:pages/map-static>
- <xref:deploy/dev-vs-production>
- <xref:pages/route-metadata>
