# Exporting and serving

## Where files go

Export writes into `wwwroot` by default (created if missing). Set `StropOptions.OutputPath` or pass `--strop-build <dir>` for another directory. Then `wwwroot` assets are copied next to the pages. The publish target (`$(PublishDir)wwwroot`) is another directory.

In export mode `AddStrop` swaps the server for a no-op one, so no port is bound. It exports before other hosted services start, then stops the app. Failures exit non-zero. Use `builder.AddStrop(...)` rather than `services.AddStrop`, which fails with a clear error if a server is registered later. You can also call `app.ExportStaticSiteAsync()` yourself.

## What Strop will touch

Strop never deletes recursively. It keeps `.strop-output.json` in the output directory: the relative path and SHA-256 of every file it wrote.

- New files are written. Files from the previous manifest that this export no longer produces are deleted, along with directories left empty. Set `CleanOutputDirectory = false` to keep them.
- If an export would overwrite a file that is not in the previous manifest (a hand-written `wwwroot/index.html`), it fails before writing anything and lists the conflicts. Rename the route or the file, or use `.ExcludeFromStaticExport()`. A file with identical content is adopted.
- If you edited a file the manifest lists, the export fails and lists it. Restore, delete or move the file.
- Custom output directories are refused when they are a filesystem root, your home directory, the content root or one of its ancestors, an ancestor of the web root, a symbolic link, or anything containing a `*.csproj`, `*.sln`, `*.slnx` or `.git` entry. `--strop-build .` fails without touching anything.
- Route segments are URL-decoded and checked. `..`, empty segments, separators, `:`, `*`, `?` and Windows device names (`con`, `nul`, `com1`) are rejected. Slugs must be safe as file names.
- Everything is rendered and checked in memory first, so a failed export leaves the old output alone.
- Files and the manifest are written to a temp file and renamed. A lock file (`.strop-output.lock`) makes a second export fail fast.
- A page that declares `@page "/x"` is rejected. Only `MapStatic` routes pages.

## Development and production

Strop endpoints win over files in `wwwroot`. Strop hides the files at the URLs it serves, so `UseStaticFiles()` never answers a Strop URL directly. That would skip authorization, CORS and caching. `/index.html`, `<route>/index.html` and `<route>.html` are served by the endpoint, with your conventions.

`StropOptions.IsDevelopment` is resolved once at startup:

| `IsDevelopment` | Development environment | Any other environment |
| --- | --- | --- |
| `null` | Renders live. | Serves the exported file, inside the endpoint. |
| `true` | Renders live. | Renders live. |
| `false` | Serves exported files. | Serves exported files. |

The default is production-first. A forgotten setting never deploys development behavior.

When serving files, only files listed in `.strop-output.json` with a matching SHA-256 are used. Pages up to 1 MB are cached in memory (64 MB total, least recently used evicted first). Replacing an exported file on disk without re-exporting has no effect on cached pages. Re-export instead of copying files over.

Responses carry the exported `Content-Type` and status code, `ETag`, and `Last-Modified`. They answer `304` to conditional requests, and support `HEAD`.

If the manifest, file or hash does not match, the page renders live and logs a warning once per route. Files outside the web root (a custom `OutputPath`) are never served.

Custom handlers (`MapStatic(pattern, handler)`) always run live. Exported copies of RSS, sitemaps and similar are hidden from static-file middleware but not served in their place.

Status-code pages and error handlers work: `app.UseStatusCodePagesWithReExecute("/404.html")` with `app.MapStatic<NotFoundPage>("/404.html")` renders the page and keeps the original status.

Endpoint filters run before Strop serves a file or renders a page, in both modes. A filter that denies the request wins.

## Deployment flow

Export, then publish the web root with the files in it: `dotnet run -- --strop-build` then `dotnet publish`, or set `<StropExportOnPublish>true</StropExportOnPublish>`. Run the published app as is. Routes that need authorization are not exported unless you call `AllowStaticExport()`, so they keep rendering live.

For a pure static host, copy the exported directory.

## Conventions

Every `MapStatic*` returns a `RouteHandlerBuilder`. Conventions apply to all endpoints it creates: the main route, the `.html` or `index.html` alias, and the paged first-page route. `WithName` names the main route only.

```csharp
app.MapStatic<AdminPage>("/admin/{Id}", (ISiteData d) => d.Reports)
   .RequireAuthorization("Editors");
```

That route stops the export, because static files cannot enforce authorization:

```
Static export refused: 1 route(s) require authorization on the live app, and static files cannot enforce it:
  - /admin/{Id}
Nothing was written.
```

Opt in per endpoint or per `MapGroup`:

```csharp
app.MapStatic<AdminPage>("/admin", ...).RequireAuthorization().ExcludeFromStaticExport(); // served live only
app.MapStatic<PrivatePage>("/members", ...).RequireAuthorization().AllowStaticExport();   // exported, so public
app.MapStatic<DraftPage>("/draft").ExcludeFromStaticExport();
```

Excluded routes are left out of `StropEndpointRegistry.GetAllRoutesAsync` (sitemaps). Linking to one from an exported page fails the export.

Group prefixes are part of the route: `app.MapGroup("/blog").MapStatic<PostPage>("/posts/{Slug}", ...)` serves, exports and links `/blog/posts/x`. A prefix with route parameters cannot be exported.

## Output style and links

`DirectoryIndex` keeps clean routes (`/about`, written to `about/index.html`). `FlatHtml` links to `/about.html`. The root and routes that already have an extension (`/rss.xml`) do not change. In `FlatHtml` mode the live app also serves the `.html` URLs.

## Paged mappings

- `MapStaticPaged(..., mapFirstPageAtRoot: true)` makes page 1 live at the root route, in export, links and the live app. `/page/1` answers `301`.
- A per-item mapping needs a route token. `/posts` alone fails with a message asking for `/posts/{Slug}`.
- `ISiteLinks` never blocks on async item delegates. During an export, `Links.To<PostPage>(new { Slug = "x" })` is checked against the routes already expanded. In live requests it is bound but not checked.
