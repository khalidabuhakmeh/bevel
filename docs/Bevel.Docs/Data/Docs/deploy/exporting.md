---
title: Export your site
description: Render every mapped page to plain files with --bevel-build, choose the output folder, and run steps such as Pagefind after the export.
order: 1
since: "0.1"
---

Run the export command when you are ready to publish, then upload the generated folder.


```bash title="Terminal"
dotnet run -c Release -- --bevel-build dist
```

An export renders every mapped page and writes plain files.

<Screenshot Src="/img/deploy/export-pipeline-light.png" Dark="/img/deploy/export-pipeline-dark.png" Alt="Six-step export diagram: probe and lock target, stage HTML and assets with fail-fast checks, journal moves, move and prune into the target folder, commit manifest and clean up, then run AfterExport hooks such as Pagefind." Caption="Bevel stages and journals every move before modifying the target folder, then runs AfterExport hooks." />

## Choose where files go

- `dotnet run -c Release -- --bevel-build` writes into `wwwroot`. It creates the folder if missing.
- Pass a directory (`--bevel-build dist`) or set <xref:BevelOptions.OutputPath> to write elsewhere. Your `wwwroot` assets are copied next to the pages.

In export mode `AddBevel` swaps the server for a no-op one, so no port is bound. It exports before other hosted services start, then stops the app. Failures exit non-zero.

> [!TIP]
> `dotnet run` applies `Properties/launchSettings.json`. If your profile sets `ASPNETCORE_ENVIRONMENT=Development`, add `--no-launch-profile` for real exports: `dotnet run -c Release --no-launch-profile -- --bevel-build`.

Use `builder.AddBevel(...)`, not `services.AddBevel`. You can also call `app.ExportStaticSiteAsync()` yourself.

## Configure from appsettings and environment

`AddBevel` binds the `Bevel` configuration section onto [`BevelOptions`](xref:reference/options) before your callback runs, so code overrides configuration:

```json title="appsettings.json"
{
  "Bevel": {
    "SiteUrl": "https://example.com",
    "PathBase": "/docs"
  }
}
```

Environment variables work too (`BEVEL__SITEURL=https://example.com`). When a value needs a registered service, use the `(options, sp)` overload (also on `AddBevelSocialCards` and `AddBevelStructuredData`):

```csharp title="Program.cs" nocompile
builder.AddBevel((options, sp) =>
    options.SiteUrl = sp.GetRequiredService<ISiteInfo>().Url);
```

### Export during publish

Set `<BevelExportOnPublish>true</BevelExportOnPublish>` in your `.csproj` so `dotnet publish` runs the export automatically (as a child process with `DOTNET_gcServer=0`; see <xref:MSBuild.BevelExportOnPublish>):

```xml title="MySite.csproj"
<PropertyGroup>
  <BevelExportOnPublish>true</BevelExportOnPublish>
</PropertyGroup>
```

### Pick an output style

`DirectoryIndex` (default) writes `about/index.html`; `FlatHtml` writes `about.html`. See <xref:pages/links#choose-an-output-style>.

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.OutputStyle = BevelOutputStyle.FlatHtml;
});
```

## Run steps after the export

:since[0.3] Run your own steps, such as a search indexer, build manifest writer, or link checker, right after files are written:

```csharp title="Program.cs" nocompile
// Inline callback
builder.AddBevel(o => o.AfterExport.Add(async (ctx, ct) =>
{
    var file = Path.Combine(ctx.OutputDirectory, "routes.txt");
    await File.WriteAllLinesAsync(file, ctx.Routes, ct);
}));

// Or a DI-registered step class
builder.Services.AddBevelExportStep<LinkCheckStep>();
```

- Steps run sequentially: `AfterExport` callbacks first, then `IBevelExportStep` services in registration order.
- A step that throws fails the export and `--bevel-build` exits non-zero.
- `IBevelExportStep` services resolve from a fresh scope per export.
- Files a step writes into the output folder are not recorded in `.bevel-output.json`, so Bevel leaves them alone on future exports.

`BevelExportContext` gives you:

| Member | What it holds |
| --- | --- |
| `OutputDirectory` | The folder Bevel wrote. |
| `PathBase` | The configured path base. |
| `SiteUrl` | The configured site URL, if any. |
| `Routes` | Every exported route. |
| `Result` | The exported files (`Route`, `RelativePath`, `FullPath`, `ByteCount`, `ContentType`). |
| `Services` | Your service provider. |

For full-text search indexing after export, install the ready-made <xref:extensions/bevel-pagefind> package (one line: `builder.Services.AddBevelPagefind()`), or see <xref:recipes/search-index> for custom indexers.

## Leave files out of the export

<Since Version="0.3" />

The export copies every file in `wwwroot` (and your asset folders). To keep a file out of the exported site, add a glob to <xref:BevelOptions.ExcludeAssets>:

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.ExcludeAssets.Add("*.map");            // any depth
    options.ExcludeAssets.Add("js/grammar-tests.html");
    options.ExcludeAssets.Add("dev/**");           // a whole folder
});
```

Patterns match the file's path in the output, ignoring case. `*` matches within a segment, `**` across segments, and a pattern without a `/` matches at any depth. For an asset folder, the path includes its `RequestPath`: a file in the folder mounted at `/img` is `img/draft/a.png`.

Excluded files are not copied and are not listed in `.bevel-output.json`. If an earlier export copied one, Bevel removes it as stale. The list is empty by default, so nothing changes until you add to it.

> [!NOTE]
> Exclusions only affect the export. Your running app still serves the files. To keep a file out of both, move it out of `wwwroot`. To skip a page, use `.ExcludeFromStaticExport()`.

## Safety checks

Bevel protects your project files and avoids half-written deploys:

- **Tracks only what it writes.** Bevel records exported files in `.bevel-output.json` inside the output directory. On the next export, stale Bevel files are removed (unless `CleanOutputDirectory` is `false`), while files Bevel never created stay untouched.
- **Refuses overwrites.** If a route would overwrite a hand-written file or a file you manually edited after an export, Bevel stops before writing output files and lists the conflicts.
- **Refuses unsafe output folders.** Bevel rejects filesystem roots, your home directory, your project directory (`.`), symlinks, or any directory containing `.csproj`, `.sln`, `.slnx` or `.git`.
- **Checks route conflicts before writing.** Duplicate output paths, unsafe route segments (`..`, `:`, `*`, `?`, Windows device names), and case-only route collisions on case-insensitive filesystems fail the export up front. Put `[Unique(IgnoreCase = true)]` on slugs to catch case collisions at build time.
- **Atomic staging.** Pages render to a temporary staging directory first. If rendering fails or you cancel, your previous output directory is left intact.

For staging internals, crash-recovery journals, trust boundaries, and symlink rules, see <xref:reference/internals#export-staging-and-manifest> and <xref:reference/security>.

## Related

- <xref:deploy/dev-vs-production>
- <xref:deploy/github-pages>
- [Export performance](xref:help/performance)
