---
title: Sub-second live reload in Bevel without fighting dotnet watch
description: Why dotnet watch felt sluggish on Bevel sites, and how in-process data reload, CSS hot-swap, and no-store dev headers cut edits from 3.8s to 277ms.
seoTitle: "Sub-Second Live Reload Without dotnet watch | Bevel"
date: 2026-12-24
tags:
  - Developer Experience
  - Live Reload
  - ASP.NET Core
---

Editing a Bevel site locally used to mean fighting `dotnet watch`. When you saved a Markdown post, .NET Hot Reload printed `No managed code changes to apply` and left the page unchanged. Switching to `dotnet watch --no-hot-reload` forced a full Kestrel restart taking nearly four seconds on every save. CSS in `Styles/` never refreshed, new posts returned `404` until you restarted, and browser heuristic caching kept serving stale stylesheets and images.

Bevel now runs an in-process live reloader during Development. You can run plain `dotnet watch` (or `dotnet run`) and see Markdown, YAML, JSON, CSS, and image edits in milliseconds without restarting the server.

## The numbers on Bevel.SampleBlog

Measured on `samples/Bevel.SampleBlog` from file save to updated DOM in Chromium:

<Screenshot Src="/img/blog/live-reload-before-after-light.png" Dark="/img/blog/live-reload-before-after-dark.png" Alt="Before and after comparison chart on Bevel.SampleBlog. Editing a Markdown post drops from 3,789 ms with manual reload to 277 ms with auto-reload (down 93%). Editing Styles/site.css goes from not watched with stale cache to 160 ms in-place CSS swap. Adding a new Markdown post goes from 404 until full restart to 239 ms auto-discovered. A YAML syntax error goes from a server crash with 4,800 ms down to a live BEVEL001 banner with 0 ms down." Caption="End-to-end timings measured on Bevel.SampleBlog in Development." />

| Workflow | Before (`--no-hot-reload`) | After (in-process live reload) |
| --- | --- | --- |
| Cold start | 5,403 ms | 2,674 ms (↓51%) |
| Edit Markdown post | 3,789 ms (manual reload) | 277 ms (14 ms warm data swap, 0 ms down) |
| Edit `Styles/site.css` | Not watched, stale cache | 160 ms (in-place `<link>` swap) |
| Add new Markdown post | `404` until full restart | 239 ms (auto-discovered) |
| Broken YAML front matter | Crash, 4,800 ms down | Live `BEVEL001` banner (0 ms down, 14 ms recovery) |

### Side-by-side recording

Watch the same four edits run concurrently against `dotnet watch --no-hot-reload` on the left and Bevel's in-process live reloader on the right.

<figure class="shot">
  <video controls playsinline muted preload="metadata" poster="/img/blog/live-reload-comparison-poster.png" aria-label="Side-by-side comparison video of Bevel.SampleBlog running dotnet watch --no-hot-reload on the left versus Bevel in-process live reload on the right across Markdown edits, CSS edits, new posts, and YAML error recovery.">
    <source src="/video/blog/live-reload-comparison.mp4" type="video/mp4" />
  </video>
  <figcaption>Side-by-side capture on Bevel.SampleBlog: dotnet watch --no-hot-reload (left) versus in-process live reload (right) across Markdown edits, CSS swaps, new files, and YAML error recovery.</figcaption>
</figure>

## Why `dotnet watch` fought a build-time static site

Four separate behaviors combined to slow down the edit loop.

- **Hot Reload only watches managed code.** Bevel generates `ISiteData` during MSBuild, so editing a Markdown, YAML, JSON, CSV, or XML file never changed compiled C#.
- **MSBuild `<Watch>` globs run once at startup.** Any new Markdown post you created after starting `dotnet watch` stayed invisible until you stopped and restarted the process.
- **Browsers cached local static files.** Without `Cache-Control: no-store` in Development, Chromium served cached CSS and images even after the server restarted.
- **Watch rebuilds spawned `git`.** `BevelGatherBuildInfo` and `MinVer` executed `git` on every rebuild, adding overhead even when only content changed.

## How Bevel's in-process live reload works

Rather than replacing `dotnet watch`, Bevel handles content, stylesheets, images, and diagnostics inside the running Development process.

### Atomic in-process `ISiteData` swap

In Development builds, generated `SiteData` stores hydrated snapshots behind a single `volatile` reference. When a file under `Data/` or `bevel.json` changes, Bevel re-runs the data pipeline in memory without spawning Roslyn or restarting Kestrel, swaps the snapshot atomically, and rolls back if loading or validation fails. Production builds and `--bevel-build` exports do not include any reload machinery.

### One recursive watcher and `/_bevel/live` SSE

A single recursive `FileSystemWatcher` covers `Data/`, `bevel.json`, `wwwroot/`, configured `AssetFolders`, and folders mapped through `MapMinifiedAssets` (such as `Styles/`). Updates broadcast over a loopback-only Server-Sent Events endpoint at `/_bevel/live`, so live reload works identically under plain `dotnet watch`, `dotnet run`, and IDE debugging.

### Instant CSS updates and no stale browser cache

When a stylesheet changes, the client script swaps matching `<link>` elements in place once the new sheet finishes loading, keeping scroll position and page state intact. Image edits cache-bust matching `<img>` tags. In Development, Bevel also sends `Cache-Control: no-store` on successful `GET` and `HEAD` responses unless you set your own `Cache-Control` header, so reloads fetch fresh HTML, CSS, and images.

<Screenshot Src="/img/blog/live-reload-css-swap.png" Alt="Side-by-side comparison on Bevel.SampleBlog showing a Styles/site.css edit. On the left, dotnet watch --no-hot-reload sits frozen at 1.23 s with no watch event. On the right, Bevel swapped the stylesheet in place in 161 ms with no page reload, turning the hero panel bright citrine." Caption="Editing Styles/site.css swaps the stylesheet in place in 161 ms with no page reload, while --no-hot-reload never sees the change." />

### Non-fatal diagnostic banner

When you save broken YAML, JSON, XML, or Markdown front matter, the server keeps the last healthy snapshot live instead of crashing. The Bevel dev toolbar displays the `BEVELnnn` error in its Shadow DOM banner, and fixing the file clears the banner automatically in about 14 ms.

<Screenshot Src="/img/blog/live-reload-error-banner-light.png" Dark="/img/blog/live-reload-error-banner-dark.png" Alt="Bevel.SampleBlog home page showing a non-fatal BEVEL001 error banner floating at the top after introducing invalid YAML in Data/Site/site.yaml. The banner reads 'Dataset Site ... While parsing a flow sequence, did not find expected , or ]. Previous healthy data is still live. Fix and save to recover automatically.' while the hero and dev toolbar stay live underneath." Caption="A syntax error in Data/Site/site.yaml shows BEVEL001 in the browser while the last healthy snapshot keeps serving 200 OK." />

### Hot Reload cache invalidation

For `.razor` and `.cs` edits, Bevel registers a `MetadataUpdateHandler` that clears internal reflection caches (`BevelResults`, route templates, and convention binders) and broadcasts a reload over `/_bevel/live` when .NET Hot Reload applies the edit.

## Live editing with `Bevel.Editor` across all three samples

If you use <xref:extensions/bevel-editor>, saving inside the editor drawer now triggers `/_bevel/live` automatically under both `dotnet watch` and `dotnet run` while keeping Edit mode active.

All three sample sites in the repository now wire up `Bevel.Editor` and `<Editable>` regions so you can try editing Markdown, YAML, JSON, XML, CSV, TOML, and JSONL straight from the browser:

- `samples/Bevel.SampleBlog` (`Data.Site`, posts, authors, `.NET` releases CSV, and primary navigation)
- `samples/Bevel.Ecommerce` (`Data.Site`, products, categories, photo credits CSV, and shipping TOML)
- `samples/Bevel.Conference` (`Data.Site`, speakers, sessions, venue TOML, sponsors CSV, and announcements JSONL)

<Screenshot Src="/img/blog/live-reload-sampleblog-editor-light.png" Dark="/img/blog/live-reload-sampleblog-editor-dark.png" Alt="Bevel.SampleBlog post page with the Bevel.Editor docked drawer open on the right editing Data/Posts/getting-started-with-bevel.md. The drawer displays the MARKDOWN badge, region jumper 2/2, reference chips for Author and Contributors in Data/Authors/authors.json, Raw and Frontmatter + Body view toggle, and the line-numbered Markdown source beside the rendered post." Caption="Bevel.Editor open on Bevel.SampleBlog showing the backing Markdown file and linked author reference chips." />

## One rule for custom singleton caches

Because `ISiteData` swaps atomically in memory during Development, a custom **Singleton** service that builds and caches derived lookups once at startup can hold stale data until restart. Register the service as **Scoped** (or **Transient**), or inject `IBevelDataChangeNotifier` and rebuild when `Generation` changes:

```csharp title="Services/PostTaxonomy.cs" nocompile
internal sealed class PostTaxonomy(
    Func<ISiteData> data,
    IBevelDataChangeNotifier? changes = null) : IPostTaxonomy
{
    private (long Generation, Index Index)? _cached;

    private Index Current
    {
        get
        {
            var gen = changes?.Generation ?? 0;
            if (_cached is { } c && c.Generation == gen)
                return c.Index;
            var built = Index.Build(data());
            _cached = (gen, built);
            return built;
        }
    }
}
```

See `samples/Bevel.SampleBlog/Services/PostTaxonomy.cs` for the thread-safe version.

## Start using it

Run your site with plain `dotnet watch` (no `--no-hot-reload` flag required):

```bash title="Terminal"
dotnet watch
```

All new defaults are on in Development and off in Production and exports. Turn individual pieces off when you need to:

- Set `options.DevTools.LiveReload = false` to disable `/_bevel/live` and the file watcher.
- Set `options.DevTools.DisableBrowserCache = false` if you need to test caching headers locally.
- Set `<BevelBuildInfoInWatch>true</BevelBuildInfoInWatch>` if you want `git` to refresh `Data.Build` on every watch rebuild.

Read more in <xref:get-started/local-development>, <xref:extensions/bevel-editor>, <xref:help/dev-tools>, and <xref:reference/options>.

Need help migrating a .NET docs site or speeding up your build pipeline? See [Bevel services](/services/) or start a thread in [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions).
