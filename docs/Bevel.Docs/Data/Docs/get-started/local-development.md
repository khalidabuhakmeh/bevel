---
title: Develop locally
seoTitle: "Local development and live reload in Bevel"
description: Run your Bevel site with in-process live reload for Data/ and CSS edits, configure IDE profiles, invalidate singleton caches, and compare Debug vs. Release.
order: 3
since: "0.4.1"
---

While you build your site, run it with `dotnet watch` or `dotnet run`. In Development, Bevel automatically reloads
content changes in memory without restarting the server, swaps stylesheets in place, disables browser heuristic caching
(`Cache-Control: no-store`), and displays non-fatal diagnostic banners when data files fail to parse.

```bash title="Terminal"
dotnet watch
```

## What updates automatically

In Development, Bevel runs an in-process live reloader over `/_bevel/live` (Server-Sent Events) that works under
`dotnet run`, IDE debugging, and `dotnet watch`:

| You edit | What happens |
|---|---|
| `Data/**/*` (Markdown, JSON, YAML, CSV, XML) or `bevel.json` | Reloaded in memory with zero server restart; browser reloads and keeps scroll position. New and deleted files are detected automatically. |
| CSS in `Styles/` (`MapMinifiedAssets`), `wwwroot/`, or `AssetFolders` | Swapped in place without reloading the page. |
| Images and fonts in `wwwroot/` or `AssetFolders` | Matching `<img>` URLs are cache-busted in place. |
| `.razor` and `.cs` files | Applied via .NET Hot Reload (`MetadataUpdateHandler` clears Bevel's reflection caches and refreshes the browser). |
| `Data/**/*.cs` schema changes | Rebuild and restart via `dotnet watch`. |

If you edit a data file and introduce a syntax error (such as broken YAML), Bevel keeps the last healthy snapshot live
and shows a diagnostic banner in the browser instead of crashing the server. Fix and save the file to recover
automatically.

## Using `dotnet watch`

Plain `dotnet watch` pairs .NET Hot Reload for Razor and C# edits with Bevel's in-process reloader for data and CSS.
If you want a full rebuild and restart on every code or `Data/**/*.cs` edit instead, pass `--no-hot-reload`:

```bash title="Terminal"
dotnet watch --no-hot-reload
```

- Set `DOTNET_WATCH_RESTART_ON_RUDE_EDIT=true` so structural C# edits restart automatically instead of waiting at a
  prompt.
- Set `DOTNET_WATCH_SUPPRESS_LAUNCH_BROWSER=1` to stop `dotnet watch` from opening a browser tab.
- Set `DOTNET_WATCH_SUPPRESS_BROWSER_REFRESH=1` to disable ASP.NET Core's separate browser-refresh script.
- Set `options.DevTools.LiveReload = false` to disable Bevel's `/_bevel/live` watcher and SSE endpoint, or
  `options.DevTools.DisableBrowserCache = false` if you need to test caching headers locally.
- Leave <xref:MSBuild.BevelBuildInfoInWatch> at its default (`false`) to skip spawning `git` on watch rebuilds, or set
  it to `true` if you need `Data.Build` refreshed during watch loops.

<Screenshot Src="/img/dev-tools/toolbar-collapsed-light.png" Dark="/img/dev-tools/toolbar-collapsed-dark.png" Alt="Sample blog post with the compact Bevel dev toolbar centered at the bottom showing panel buttons, status indicators, and links for /_bevel, move, and hide controls." Caption="The development toolbar appears automatically in Development mode for inspecting routes, data, and diagnostics." />

## Caching `ISiteData` in singleton services

Because `ISiteData` swaps atomically in memory during Development live reload, any custom **Singleton** service that
computes and caches derived data from `ISiteData` once at startup will hold stale data until you restart.

To keep derived caches fresh, either register the service as **Scoped** (or **Transient**), or inject
`IBevelDataChangeNotifier` and rebuild the cache whenever `Generation` changes (or subscribe to `Reloaded`):

```csharp title="Services/PostTaxonomy.cs" nocompile
internal sealed class PostTaxonomy(
    Func<ISiteData> data,
    IBevelDataChangeNotifier? changes = null) : IPostTaxonomy
{
    private readonly object _gate = new();
    private (long Generation, Index Index)? _cached;

    private Index Current
    {
        get
        {
            var gen = changes?.Generation ?? 0;
            if (_cached is { } c && c.Generation == gen)
                return c.Index;
            lock (_gate)
            {
                gen = changes?.Generation ?? 0;
                if (_cached is { } c2 && c2.Generation == gen)
                    return c2.Index;
                var built = Index.Build(data());
                _cached = (gen, built);
                return built;
            }
        }
    }
}
```

See `samples/Bevel.SampleBlog/Services/PostTaxonomy.cs` for the complete reference example.

## IDE launch profiles

In Rider or Visual Studio, add a watch profile next to your normal run profile in `Properties/launchSettings.json`. The
templates include both profiles.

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
          "watch --launch-profile \"MySite (run)\"",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development",
        "DOTNET_WATCH_RESTART_ON_RUDE_EDIT": "true"
      }
    }
  }
}
```

Keep the `run` profile first so plain `dotnet run` picks it up and you can attach the debugger when you need it.

- Open the page using the URL `dotnet watch` prints; files opened directly from disk do not reload.

## Debug versus Release

`dotnet watch` and `dotnet run` use a **Debug** build, which runs build-time code as `Development`:

- **Dev tools are on.** A toolbar appears at the bottom of every page, and `/_bevel` shows your routes, datasets and
  diagnostics. See <xref:help/dev-tools>.
- **Drafts stay visible** when you filter drafts with `!env.IsDevelopment()`. See <xref:content/drafts>.

When you export for publishing, always pass `-c Release`:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

A Release build runs build-time code as `Production`, drops drafts, and turns dev tools off.
See <xref:content/build-environment> and <xref:deploy/exporting>.

## Related

- <xref:help/dev-tools>
- <xref:extensions/bevel-editor>
- <xref:content/drafts>
- <xref:deploy/exporting>
- <xref:deploy/dev-vs-production>
- [How Bevel's in-process live reload works in .NET](/blog/in-process-live-reload-dotnet/)
