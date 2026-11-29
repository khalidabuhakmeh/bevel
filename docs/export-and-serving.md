# Exporting and serving

## Where files go

Export writes into `wwwroot` by default (created if missing). Set `BevelOptions.OutputPath` or pass `--bevel-build <dir>` for another directory. Then `wwwroot` assets are copied next to the pages. The publish target (`$(PublishDir)wwwroot`) is another directory.

In export mode `AddBevel` swaps the server for a no-op one, so no port is bound. It exports before other hosted services start, then stops the app. Failures exit non-zero. Use `builder.AddBevel(...)` rather than `services.AddBevel`, which fails with a clear error if a server is registered later. You can also call `app.ExportStaticSiteAsync()` yourself.

## What Bevel will touch

Bevel never deletes recursively. It keeps `.bevel-output.json` in the output directory: the relative path and SHA-256 of every file it wrote.

- New files are written. Files from the previous manifest that this export no longer produces are deleted, along with directories left empty. Set `CleanOutputDirectory = false` to keep them.
- If an export would overwrite a file that is not in the previous manifest (a hand-written `wwwroot/index.html`), it fails before writing anything and lists the conflicts. Rename the route or the file, or use `.ExcludeFromStaticExport()`. A file with identical content is adopted.
- If you edited a file the manifest lists, the export fails and lists it. Restore, delete or move the file.
- Custom output directories are refused when they are a filesystem root, your home directory, the content root or one of its ancestors, an ancestor of the web root, a symbolic link, or anything containing a `*.csproj`, `*.sln`, `*.slnx` or `.git` entry. `--bevel-build .` fails without touching anything.
- Two routes with the same output path fail the export. Two routes whose paths differ only by case (`/Foo` and `/foo`) depend on the output directory. Bevel probes it with a temporary file. On a case-insensitive file system (Windows, macOS by default) the export fails before writing and names both routes. On a case-sensitive one both files are written and Bevel logs a warning, because the site will break when it is copied to a case-insensitive host. Use `[Unique(IgnoreCase = true)]` on slugs to catch this at build time.
- Route segments are URL-decoded and checked. `..`, empty segments, separators, `:`, `*`, `?` and Windows device names (`con`, `nul`, `com1`) are rejected. Slugs must be safe as file names.
- Each page is rendered straight into a staging directory (`.bevel-staging-<id>`) next to the output directory, so memory stays bounded by one page instead of the whole site. Only the path, hash and size of each file are kept. All paths and links are checked, and every conflict reported, before the output directory is touched. If anything fails or the export is cancelled, the staging directory is deleted and the old output is left alone.
- Only then are changed files moved from staging into place (a rename on the same volume) and stale files removed. Unchanged files are not touched. The manifest is written last. Assets are copied directly from their source.
- The staging directory is never inside the output directory, the web root or an asset folder (when you export into `wwwroot`, it sits beside it). A directory left by a crashed export is removed by the next export, only if it contains Bevel's marker file and no running export holds it.
- Before the first change, the export writes `.bevel-output.pending.json` (temp file, then move): the old manifest's hashes plus the planned ones, per path. If the export dies midway, the next one accepts any hash listed there as Bevel's own (a half-replaced output repairs itself); a hash in neither the manifest nor the journal is still a user edit and is refused. The journal is deleted after the final manifest is written. While it exists, Production serving treats exported files as unverified and falls back live (with the usual warning).
- A lock file (`.bevel-output.lock`) makes a second export fail fast.

## Export performance

An export runs in phases: expand the mappings, plan and check every output path, render pages, compare with the previous manifest, commit, then clean up and write the manifest.

**Parallel rendering.** Pages render at the same time, up to `BevelOptions.ExportParallelism` (default `Math.Clamp(Environment.ProcessorCount / 2, 1, 8)`; must be at least 1). The files and the `.bevel-output.json` manifest are byte-identical for every value, and files stay in route order.

```csharp
builder.AddBevel(options => options.ExportParallelism = 1); // render one page at a time
```

- Every page renders in its own DI scope and request, but singletons, static fields and caches are shared. Page components and the services they use must be thread-safe, and a service that is created lazily must be created safely. Bevel's own state is: the route sets and the excluded routes are read-only during rendering, and the link caches are concurrent.
- If your code is not thread-safe, set `ExportParallelism = 1`. That renders one page at a time, in order.
- All output paths are checked (duplicates, containment, asset folders and static assets) before the first page renders, so path errors are reported first. Before this change a path error on a later route was only found after the earlier pages had rendered.
- If several pages fail, the error of the first failing route in route order is thrown, whatever the timing, and pages after the first failure are not started. Cancellation stops the export and propagates. Either way staging is deleted and existing output is untouched.

**Hashing.** Each page is hashed while it is written, and an existing file in the output directory is hashed at most once per export.

**Garbage collection.** The Web SDK enables server GC, which suits a busy site but lets an export grow to several times the live data. Bevel does not change your site's GC. The publish export (`BevelExportOnPublish`) starts the child process with `DOTNET_gcServer=0` unless `DOTNET_gcServer` is already set. For `dotnet run -- --bevel-build` and CI, set it yourself: `DOTNET_gcServer=0 dotnet run -c Release -- --bevel-build`, or cap the heap with `DOTNET_GCHeapHardLimit=0x40000000` (1 GB).

Measured on a stress site (Apple M4 Pro, 14 cores, Release), 1,000 and 10,000 generated posts (1,513 and 14,252 files):

| | 1,000 posts | 10,000 posts |
|---|---|---|
| Before (sequential), server GC | 2.5–2.9 s, 765 MB | 27.4–27.9 s, 2.6 GB |
| Before, `DOTNET_gcServer=0` | 2.2–2.8 s, 224 MB | 27.4–28.1 s, 1.0–1.1 GB |
| Now (7 workers: the default on 14 cores), server GC | 0.74 s, 643 MB | 8.9–9.2 s, 3.4–3.6 GB |
| Now, `DOTNET_gcServer=0` | 0.84 s, 238 MB | 9.3–9.6 s, 1.4 GB |

Parallel rendering costs more CPU in total (about 1.7 times the user time at 10,000 posts) and a larger heap, which is why workstation GC matters more now. If memory is tight, lower `ExportParallelism`.
- A page that declares `@page "/x"` is rejected. Only `MapStatic` routes pages.

## Development and production

Everything in this section applies when your ASP.NET Core app serves the site. On a pure static host (GitHub Pages, Netlify, S3, Azure Static Web Apps or any web server), Bevel does not run: the host serves the exported files as they are. Verified-file serving and the live fallback do not exist there, so configure 404 pages, fallbacks and redirects with your host.

Bevel endpoints win over files in `wwwroot`. Bevel hides the files at the URLs it serves, so `UseStaticFiles()` never answers a Bevel URL directly. That would skip authorization, CORS and caching. `/index.html`, `<route>/index.html` and `<route>.html` are served by the endpoint, with your conventions.

`BevelOptions.IsDevelopment` is resolved once at startup:

| `IsDevelopment` | Development environment | Any other environment |
| --- | --- | --- |
| `null` | Renders live. | Serves the exported file, inside the endpoint. |
| `true` | Renders live. | Renders live. |
| `false` | Serves exported files. | Serves exported files. |

The default is production-first. A forgotten setting never deploys development behavior.

When serving files, only files listed in `.bevel-output.json` with a matching SHA-256 are used. Pages up to 1 MB are cached in memory (64 MB total, least recently used evicted first). Replacing an exported file on disk without re-exporting has no effect on cached pages. Re-export instead of copying files over.

Responses carry the exported `Content-Type` and status code, `ETag`, and `Last-Modified`. They answer `304` to conditional requests, and support `HEAD`.

If the manifest, file or hash does not match, the page renders live and logs a warning once per route. Files outside the web root (a custom `OutputPath`) are never served.

Handler routes (`MapStatic(pattern, handler)`, such as RSS, sitemaps and JSON) are served the same way: the verified file with its recorded `Content-Type` and status, and the handler does not run. Bevel appends one endpoint filter after all conventions, so your filters, authorization, CORS and output caching still run first; the handler keeps its normal parameter binding for the live and fallback paths. Excluded routes (`.ExcludeFromStaticExport()`) and plain `app.MapGet` endpoints run live.

Status-code pages and error handlers work: `app.UseStatusCodePagesWithReExecute("/404.html")` with `app.MapStatic<NotFoundPage>("/404.html")` renders the page and keeps the original status.

Endpoint filters run before Bevel serves a file or renders a page, in both modes. A filter that denies the request wins.

## Data built for Development

The generated data records the environment build-time code ran under. If you export data built for `Development` (a Debug build is Development), Bevel logs a warning: content meant only for Development, such as drafts, may be included. It is a warning, not an error. Build with `-c Release` or set `ASPNETCORE_ENVIRONMENT=Production` to export production data.

## Deployment flow

Export, then publish the web root with the files in it: `dotnet run -- --bevel-build` then `dotnet publish`, or set `<BevelExportOnPublish>true</BevelExportOnPublish>`. Run the published app as is. Routes that need authorization are not exported unless you call `AllowStaticExport()`, so they keep rendering live.

For a pure static host, upload the exported directory. The host serves the files, so set up 404 pages, fallbacks and redirects in its settings (for example a `404.html` page, or the host's redirect rules).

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

Excluded routes are left out of `BevelEndpointRegistry.GetAllRoutesAsync`. `GetRoutesAsync` lists them with `IsExported = false`. Linking to one from an exported page fails the export.

Group prefixes are part of the route: `app.MapGroup("/blog").MapStatic<PostPage>("/posts/{Slug}", ...)` serves, exports and links `/blog/posts/x`. A prefix with route parameters cannot be exported.

## Output style and links

`DirectoryIndex` keeps clean routes (`/about`, written to `about/index.html`). `FlatHtml` links to `/about.html`. The root and routes that already have an extension (`/rss.xml`) do not change. In `FlatHtml` mode the live app also serves the `.html` URLs.

## Paged mappings

- `MapStaticPaged(..., mapFirstPageAtRoot: true)` makes page 1 live at the root route, in export, links and the live app. `/page/1` answers `301`.
- A per-item mapping needs a route token. `/posts` alone fails with a message asking for `/posts/{Slug}`.
- `ISiteLinks` never blocks on async item delegates. During an export, `Links.To<PostPage>(new { Slug = "x" })` is checked against the routes already expanded. In live requests it is bound but not checked.

## Asset folders

`BevelOptions.AssetFolders` serves and exports files that live next to your content (images, diagrams), for example `new("Data/Posts", "/posts", "*.png", "*.svg")`.

- **Validation** at startup and on export: the source must exist, `RequestPath` must start with `/` (a trailing `/` is dropped), at least one pattern is required, patterns must not contain `..`, and the source must not overlap the web root.
- **Live serving** is static-file middleware that Bevel adds after your pipeline in every environment, so `UsePathBase` and Bevel pages come first. Files that do not match a pattern, hidden files and directory listings are `404`. Content types follow `UseStaticFiles`. In Production the source folder is still the source of truth; the exported copies are the same files.
- **Export** copies each match to `<output>/<RequestPath>/<relative path>` (never prefixed with `PathBase`) and records it in `.bevel-output.json`. Removed sources are deleted on the next export. They count in `BevelExportResult.AssetsCopied` and the "assets" figure in the export log and stats.
- **Collisions** fail the export before anything is written, naming both sides: an asset and a page route, two assets, or an asset and a `wwwroot` file. Paths that differ only by case follow the same rule as routes.
- **Symbolic links** (and Windows reparse points), whether a file or any directory below the source, are never followed: they are not served (`404`), not exported, and the export logs each skipped link once. The source folder itself may be a link.
- Assets are not data: the prebuild never reads them.

### Rewriting relative image URLs

A page at `/posts/my-post` has no trailing slash, so a browser resolves `![x](diagram.svg)` to `/posts/diagram.svg`. Hosts that redirect to `/posts/my-post/` (GitHub Pages) make it work. Bevel's own server does not. To be safe everywhere, and under `PathBase` or `FlatHtml`, rewrite relative image URLs in your Markdown component. A Markdown component is the natural place for this, for example:

```csharp
// html: the rendered post; slug: the post's slug; links: ISiteLinks
static string RewriteImages(string html, string slug, ISiteLinks links) =>
    System.Text.RegularExpressions.Regex.Replace(html, "(<img[^>]*?\\ssrc=\")(?![a-z]+:|/)([^\"]+)\"",
        m => m.Groups[1].Value + links.Asset("/posts/" + slug + "/") + m.Groups[2].Value + "\"");
```

## Path base

Set `BevelOptions.PathBase` when the site lives under a sub-path, such as `https://you.github.io/repo/`.

```csharp
builder.AddBevel(options => options.PathBase = "/repo");
```

- **Export layout does not change.** Files are written at unprefixed paths: `posts/x/index.html`, not `repo/posts/x/index.html`. Upload the output folder so it is served at `/repo/`.
- **Links change.** `Links.To(...)` returns `/repo/posts/x/` and `Links.Asset("/css/site.css")` returns `/repo/css/site.css`. Absolute URLs are not touched.
- **Rendering sees it.** During export, pages render with `HttpRequest.PathBase` set to the option, so `NavigationManager` and `<base href>` agree.
- **The option wins** over the request's `PathBase`, so nothing is prefixed twice. If it is empty, live requests use the request's `PathBase`.
- **Live hosting.** Bevel never calls `UsePathBase`. Call `app.UsePathBase("/repo")` before the Bevel endpoints. Routing and the exported-file server then see unprefixed paths.
- **Hand-written `href`s are not rewritten.** Use `Links`, or `<base href="@Links.Asset("/")" />` in your layout.

GitHub Pages example:

```csharp
builder.AddBevel(options =>
{
    if (builder.Configuration["Site:PathBase"] is { Length: > 0 } pathBase)
        options.PathBase = pathBase;
});
```

Run the export with `Site__PathBase=/repo dotnet run -- --bevel-build dist`, then publish `dist`.
