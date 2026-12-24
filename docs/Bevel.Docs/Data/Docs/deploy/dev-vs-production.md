---
title: Development and production
description: How your ASP.NET Core app serves a Bevel site live, when it renders pages and when it serves exported files, and how to change that.
order: 5
since: "0.1"
---

This page applies when your ASP.NET Core app serves the site. On a pure static host (GitHub Pages, Netlify, S3, Azure Static Web Apps, or any web server), Bevel does not run — the host serves the exported files directly.

```csharp title="Program.cs"
// the default
builder.AddBevel(options => options.IsDevelopment = null);
```

<xref:BevelOptions.IsDevelopment> decides how the app answers pages. Bevel resolves it once at startup:

| `IsDevelopment` | Development environment | Any other environment |
| --- | --- | --- |
| `null` (default) | Renders live. | Serves the exported file, inside the endpoint. |
| `true` | Renders live. | Renders live. |
| `false` | Serves exported files. | Serves exported files. |

The default is production-first. A forgotten setting never deploys development behavior.

<Screenshot Src="/img/deploy/serving-flow-light.png" Dark="/img/deploy/serving-flow-dark.png" Alt="Diagram comparing development with dotnet watch --no-hot-reload, Option A static export to dist/ for static hosts, and Option B live ASP.NET Core hosting with dotnet publish." Caption="One Bevel project supports live development, static export, and ASP.NET Core hosting." />

## Dev tools

<Since Version="0.7" />

In Development, Bevel also serves a toolbar, a `/_bevel` page and a JSON API that show your build, routes, data and diagnostics. They never run in other environments or during an export, and they only answer requests from your machine. See <xref:help/dev-tools>.

## How exported files are served

When serving exported files in Production:

- **Bevel endpoints win over `wwwroot`.** Requests route through your endpoint so authorization, CORS, and caching always run (parameter tail routes yield to real files unless guarded — see <xref:deploy/authorization>).
- **Hash verification.** Only files listed in `.bevel-output.json` with a matching SHA-256 are served. If a file is missing or edited on disk, Bevel renders live and logs a warning once per route.
- **In-memory cache.** Pages up to 1 MB are cached (64 MB LRU total). Re-export instead of overwriting files on disk.
- **HTTP headers.** Responses carry recorded `Content-Type`, status code, `ETag`, and `Last-Modified`, and support `304` and `HEAD`.
- **Filters run first.** Endpoint filters run before serving a file or rendering a page. Files outside `wwwroot` (custom `OutputPath`) are never served.

## Trailing-slash redirects

:since[0.11] By default, `/about` and `/about/` both return 200 and Bevel never redirects. Set <xref:BevelOptions.TrailingSlash> to `Never` or `Always` and the other form gets a 301 to the canonical one, in Development and in Production.

- It applies to Bevel page components only, on `GET` and `HEAD`. Handler routes (`MapStatic(pattern, handler)`, `MapStaticItems`), other endpoints, static files, dev tools, `/index.html` and `.html` aliases, the root and routes with an extension are not redirected.
- It runs after authorization and endpoint filters. An unauthenticated request for the other form gets the challenge, not a 301.
- It keeps the path base and the query string.
- The first page of a paged list, such as `/blog/page/1`, redirects to the canonical root in one hop.
- Bevel never redirects during an export.
- Set <xref:BevelOptions.RedirectToCanonicalSlash> to `false` to keep the link shape without the 301.

See <xref:pages/links#choose-a-trailing-slash-policy>.

## Cache headers for fingerprinted assets

:since[0.17] When you enable <xref:BevelOptions.Fingerprinting> and host the ASP.NET Core app itself, call `app.UseBevelAssetCaching()` before `app.UseStaticFiles()`:

```csharp title="Program.cs" nocompile
builder.AddBevel(o => o.Fingerprinting.Enabled = true);

var app = builder.Build();
app.UseBevelAssetCaching();
app.UseStaticFiles();
```

In non-Development environments, the middleware reads the `fingerprints` map from `.bevel-output.json` and adds `Cache-Control: public, max-age=31536000, immutable` to matching `2xx` and `304` `GET`/`HEAD` responses when no `Cache-Control` header is already set. It does nothing in Development.

## Handler routes

Routes made with `MapStatic(pattern, handler)` (RSS, sitemaps, JSON) follow the same rules. In Production, Bevel serves the verified file with its recorded `Content-Type` and status, and your handler does not run. Bevel appends one endpoint filter after all conventions, so your filters, authorization, CORS, and output caching run first. In Development, or when the file is missing or modified, the handler runs live and keeps its normal parameter binding.

Routes marked `.ExcludeFromStaticExport()` and plain `app.MapGet` endpoints always run live. They are not served from the export.

## Status-code pages

Re-execute unknown routes against your mapped `/404.html` page while preserving the original status code:

```csharp title="Program.cs" nocompile
app.UseStatusCodePagesWithReExecute("/404.html");
app.MapStatic<NotFoundPage>("/404.html");
```

## Data built for Development

The generated data records the environment the build-time code ran under. If you export data built for `Development` (a Debug build is Development), Bevel logs a warning. Content meant only for Development, such as drafts, may be included. The mismatch logs a warning rather than failing the export.

Build with `-c Release`, or set `ASPNETCORE_ENVIRONMENT=Production`, to export production data. See <xref:content/build-environment>.

## Live reload

<Since Version="0.4.1" />

During local development, run `dotnet watch` (or `dotnet run`) for in-process `Data/` reload, in-place CSS swaps, and
automatic browser refresh without restarting the server. See <xref:get-started/local-development> for IDE launch
profiles, `IBevelDataChangeNotifier`, and environment variable options.

## Deployment flow

Export first, then publish the web root with the exported files inside it:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
dotnet publish -c Release
```

Or add `<BevelExportOnPublish>true</BevelExportOnPublish>` to your `.csproj` so `dotnet publish` exports automatically. Routes that require authorization stay live unless you opt in with `AllowStaticExport()`.

## Related

- <xref:deploy/authorization>
- <xref:deploy/exporting>
- <xref:deploy/other-hosts>
