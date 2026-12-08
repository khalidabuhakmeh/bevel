---
title: Development and production
description: How your ASP.NET Core app serves a Bevel site live, when it renders pages and when it serves exported files, and how to change that.
order: 5
since: "0.1"
---

This matters only if an ASP.NET Core app, not a static host, serves your site. It decides whether visitors get live-rendered pages or the files from your last export.


```csharp title="Program.cs"
// the default
builder.AddBevel(options => options.IsDevelopment = null);
```

This page applies when your ASP.NET Core app serves the site. On a pure static host (GitHub Pages, Netlify, S3, Azure Static Web Apps or any web server), Bevel does not run. The host serves the exported files, so there is no verified-file serving and no live fallback.

<xref:BevelOptions.IsDevelopment> decides how the app answers pages. Bevel resolves it once at startup.

| `IsDevelopment` | Development environment | Any other environment |
| --- | --- | --- |
| `null` (default) | Renders live. | Serves the exported file, inside the endpoint. |
| `true` | Renders live. | Renders live. |
| `false` | Serves exported files. | Serves exported files. |

The default is production-first. A forgotten setting never deploys development behavior.

![Diagram: when an ASP.NET Core app serves the site, Development renders pages live. In other environments Bevel serves the exported file when it matches its recorded hash, and renders live with a warning when the file is missing or changed. On a static host, the host serves the files and handles fallbacks.](https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/assets/readme/serving.svg)

## Dev tools

<Since Version="0.7" />

In Development, Bevel also serves a toolbar, a `/_bevel` page and a JSON API that show your build, routes, data and diagnostics. They never run in other environments or during an export, and they only answer requests from your machine. See <xref:help/dev-tools>.

## How exported files are served

- Bevel endpoints win over files in `wwwroot`. Bevel hides the files at the URLs it serves, so `UseStaticFiles()` never answers a Bevel URL directly. That would skip authorization, CORS and caching. `/index.html`, `<route>/index.html` and `<route>.html` are served by the endpoint, with your conventions. A route with a bare parameter tail, such as `/{Section}/{Slug}`, yields to a real file with an extension unless the route has an access guard. See <xref:deploy/authorization>.
- Only files listed in `.bevel-output.json` with a matching SHA-256 are used.
- Bevel caches pages up to 1 MB in memory (64 MB total, least recently used evicted first). Replacing an exported file on disk without re-exporting has no effect on cached pages. Re-export instead of copying files over.
- Responses carry the exported `Content-Type` and status code, `ETag` and `Last-Modified`. They answer `304` to conditional requests and support `HEAD`.
- If the manifest, file or hash does not match, the page renders live and logs a warning once per route. Files outside the web root (a custom `OutputPath`) are never served.
- Endpoint filters run before Bevel serves a file or renders a page, in both modes. A filter that denies the request wins.

## Trailing-slash redirects

:since[0.11] By default, `/about` and `/about/` both return 200 and Bevel never redirects. Set <xref:BevelOptions.TrailingSlash> to `Never` or `Always` and the other form gets a 301 to the canonical one, in Development and in Production.

- It applies to Bevel page components only, on `GET` and `HEAD`. Handler routes (`MapStatic(pattern, handler)`, `MapStaticItems`), other endpoints, static files, dev tools, `/index.html` and `.html` aliases, the root and routes with an extension are not redirected.
- It runs after authorization and endpoint filters. An unauthenticated request for the other form gets the challenge, not a 301.
- It keeps the path base and the query string.
- The first page of a paged list, such as `/blog/page/1`, redirects to the canonical root in one hop.
- Bevel never redirects during an export.
- Set <xref:BevelOptions.RedirectToCanonicalSlash> to `false` to keep the link shape without the 301.

See <xref:pages/links#choose-a-trailing-slash-policy>.

## Handler routes

Routes made with `MapStatic(pattern, handler)` (RSS, sitemaps, JSON) follow the same rules. In Production, Bevel serves the verified file with its recorded `Content-Type` and status, and your handler does not run. Bevel appends one endpoint filter after all conventions, so your filters, authorization, CORS and output caching run first. In Development, or when the file is missing or modified, the handler runs live and keeps its normal parameter binding.

Routes marked `.ExcludeFromStaticExport()` and plain `app.MapGet` endpoints always run live. They are not served from the export.

## Status-code pages

`app.UseStatusCodePagesWithReExecute("/404.html")` with `app.MapStatic<NotFoundPage>("/404.html")` renders the page and keeps the original status.

## Data built for Development

The generated data records the environment build-time code ran under. If you export data built for `Development` (a Debug build is Development), Bevel logs a warning. Content meant only for Development, such as drafts, may be included. It is a warning, not an error.

Build with `-c Release`, or set `ASPNETCORE_ENVIRONMENT=Production`, to export production data. See <xref:content/build-environment>.

## Live reload :since[0.4.1]

Run the site with `dotnet watch --no-hot-reload`. Edit a Markdown, JSON or `.cs` file under `Data/`, or `bevel.json`, and the prebuild runs again, the app restarts and the browser refreshes by itself. On this docs site that takes about 5 to 8 seconds.

```bash title="Terminal"
dotnet watch --no-hot-reload
```

Plain `dotnet watch` does not do this for `Data/` files. It hot reloads C# and Razor and sees the change in your `.md` file, but it has nothing to apply: it reports `No managed code changes to apply`, builds nothing and the prebuild never runs. `--no-hot-reload` rebuilds and restarts on source and data changes, so the prebuild runs and the page changes.

| You edit | What happens |
| --- | --- |
| `Data/**/*` (Markdown, JSON, YAML, `.cs`) or `bevel.json` | Rebuild, prebuild runs, app restarts, browser refreshes. |
| `.razor`, `.cs` in `Pages/` or `Components/` | Rebuild, restart, browser refreshes. |
| `wwwroot` CSS and JS | Static asset update applied in place; browser refreshes. |

The cost is that Razor and C# edits restart the app instead of applying in place. Bevel sites are small, so the restart is quick. If you mostly edit components, plain `dotnet watch` hot reloads them faster, and you restart by hand (`Ctrl+R` in the watch terminal) after editing data.

In Rider or Visual Studio, add a launch profile that runs the watcher, next to the normal profile:

```json title="Properties/launchSettings.json"
{
  "profiles": {
    "MySite (run)": {
      "commandName": "Project",
      "launchBrowser": true,
      "applicationUrl": "http://localhost:5000",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development"
      }
    },
    "MySite (watch)": {
      "commandName": "Executable",
      "executablePath": "dotnet",
      "commandLineArgs":
          "watch --no-hot-reload --launch-profile \"MySite (run)\"",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development"
      }
    }
  }
}
```

Keep the `run` profile first: `dotnet run` and `dotnet watch` use the first profile when you pass none, and they cannot start an `Executable` profile. The `watch` profile starts `dotnet watch`, which uses the `run` profile for the URL, the environment and opening the browser. Use the `run` profile when you need the debugger, because the watch profile does not attach one. The templates and this docs site ship both profiles.

For apps using `WebApplication.CreateBuilder`, `DOTNET_ENVIRONMENT` takes precedence over `ASPNETCORE_ENVIRONMENT` if both are set. If neither is set, the environment defaults to `Production`.

- The browser refresh script is added only to HTML pages that have a `</body>` tag, in Development. Bevel pages work with it, and nothing in your site needs to change.
- A page opened from a file or another origin does not reload. Use the URL `dotnet watch` prints.
- Set `DOTNET_WATCH_SUPPRESS_LAUNCH_BROWSER=1` to stop `dotnet watch` opening a browser tab. Set `DOTNET_WATCH_SUPPRESS_BROWSER_REFRESH=1` to turn the refresh off.
- If a loader reads something outside `Data/` (a database, an API), see <xref:MSBuild.BevelPrebuildAlwaysRun>.

## Deployment flow

1. Export, then publish the web root with the files in it: run `dotnet run -- --bevel-build` then `dotnet publish`, or set `<BevelExportOnPublish>true</BevelExportOnPublish>`.
2. Run the published app as is.

Routes that need authorization are not exported unless you call `AllowStaticExport()`, so they keep rendering live.

For a pure static host, upload the exported directory. Set up 404 pages, fallbacks and redirects in the host's settings.

> [!NOTE]
> **Why it works this way.** A file in `wwwroot` can skip your authorization and caching. Serving it from the Bevel endpoint keeps those rules in force, and the hash check stops a stale or edited file from reaching visitors.

## Related

- <xref:deploy/authorization>
- <xref:deploy/exporting>
- <xref:deploy/other-hosts>
