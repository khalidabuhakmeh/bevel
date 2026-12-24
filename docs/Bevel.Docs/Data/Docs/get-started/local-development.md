---
title: Develop locally
seoTitle: "Run and reload a Bevel site locally with dotnet watch"
description: Run your Bevel site with live reload for Data/ edits, configure IDE launch profiles, and understand Debug versus Release builds.
order: 3
since: "0.4.1"
---

While you build your site, run it with `dotnet watch --no-hot-reload`. Pages render live on every request, and editing
files under `Data/` rebuilds your typed data and refreshes the browser.

```bash title="Terminal"
dotnet watch --no-hot-reload
```

<Screenshot Src="/img/dev-tools/toolbar-collapsed-light.png" Dark="/img/dev-tools/toolbar-collapsed-dark.png" Alt="Sample blog post with the compact Bevel dev toolbar centered at the bottom showing panel buttons, status indicators, and links for /_bevel, move, and hide controls." Caption="The development toolbar appears automatically in Development mode for inspecting routes, data, and diagnostics." />

## Why `--no-hot-reload` matters

Plain `dotnet watch` hot-reloads C# and Razor changes, but skips the build step when you edit Markdown, JSON or YAML
under `Data/`. Plain `dotnet watch` prints `No managed code changes to apply`, and your content does not update.

Adding `--no-hot-reload` rebuilds and restarts on both code and data edits:

| You edit                                                  | What happens                                             |
|-----------------------------------------------------------|----------------------------------------------------------|
| `Data/**/*` (Markdown, JSON, YAML, `.cs`) or `bevel.json` | Rebuild, prebuild runs, app restarts, browser refreshes. |
| `.razor`, `.cs` in `Pages/` or `Components/`              | Rebuild, restart, browser refreshes.                     |
| `wwwroot` CSS and JS                                      | Static asset update applied in place; browser refreshes. |

When you save a file under `Data/`, the watch output confirms the rebuild:

```text
dotnet watch ⌚ File changed: ./Data/Site/site.json.
dotnet watch ⌚ Building ...
dotnet watch ⌚ Started
```

If you are editing only Razor components and want faster updates, run plain `dotnet watch` and press `Ctrl+R` in the
terminal after editing data files.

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
          "watch --no-hot-reload --launch-profile \"MySite (run)\"",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development"
      }
    }
  }
}
```

Keep the `run` profile first so plain `dotnet run` picks it up and you can attach the debugger when you need it.

- Set `DOTNET_WATCH_SUPPRESS_LAUNCH_BROWSER=1` to stop `dotnet watch` from opening a browser tab.
- Set `DOTNET_WATCH_SUPPRESS_BROWSER_REFRESH=1` to disable automatic browser refresh.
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
- <xref:content/drafts>
- <xref:deploy/exporting>
- <xref:deploy/dev-vs-production>
