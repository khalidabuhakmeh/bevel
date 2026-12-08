---
title: Options
description: Every BevelOptions setting with its type, default and meaning.
order: 3
---

Most sites set a few of these in `AddBevel`: where the site is hosted and how the export behaves. The example below shows the common ones, and the sections after it list every option.


```csharp title="Program.cs"
builder.AddBevel(options =>
{
    options.PathBase = "/repo";
    options.SiteUrl = "https://me.github.io";
});
```

The options most sites set, in one place:

```csharp title="Program.cs" nocompile
using Bevel;

var builder = WebApplication.CreateBuilder(args);

builder.AddBevel(options =>
{
    // Host under https://me.github.io/repo/
    options.PathBase = "/repo";
    options.RewriteHtmlLinks = true;
    options.SiteUrl = "https://me.github.io";

    // Export behavior
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.ExportParallelism = 4;
    options.ExcludeAssets.Add("*.map");
    options.LogStats = true;

    // Run after the files are written
    options.AfterExport.Add((context, cancellationToken) =>
    {
        Console.WriteLine($"Wrote {context.OutputDirectory}");
        return Task.CompletedTask;
    });
});
```

Each row below shows the type, the default and what the setting does. Project-file settings live on <xref:reference/msbuild-properties>.

Use `AddBevel` on the `WebApplicationBuilder`, not on `IServiceCollection`. The builder version makes export mode work.

## Development mode

Whether the site renders live or serves exported files, and the dev tools toolbar.

<OptionsTable For="BevelOptions" Only="IsDevelopment, DevTools" />

## Output

Where the export goes, how files are laid out, and when it runs.

<OptionsTable For="BevelOptions" Only="OutputPath, OutputStyle, CleanOutputDirectory, ExportOnStart, ExportOutputPath" />

## Pages

How pages are wrapped when they are written.

<OptionsTable For="BevelOptions" Only="DefaultLayout, PrependDoctype" />

## Static assets

Which files from your static folders reach the output.

<OptionsTable For="BevelOptions" Only="CopyStaticAssets, StaticAssetsPath, AssetFolders, ExcludeAssets" />

## Hosting and links

Where the exported site will live, so links and absolute URLs come out right.

<OptionsTable For="BevelOptions" Only="PathBase, SiteUrl, RewriteHtmlLinks, TrailingSlash, RedirectToCanonicalSlash" />

## Export run

Speed, logging and a hook that runs after the files are written.

<OptionsTable For="BevelOptions" Only="ExportParallelism, LogStats, AfterExport" />

> [!NOTE]
> **Why it works this way.** Bevel decides export mode lazily, from your options plus the command line. It never runs your callback early, so the values you set are the values it uses.

> [!NOTE]
> Dev tools options (`BevelDevToolsOptions`: `Enabled`, `Toolbar`, `Path`, `AllowRemote`, `AllowedHosts` and `PanelTimeout`) are set on `options.DevTools` and are described on <xref:help/dev-tools#options>.

> [!NOTE]
> Social card options (`BevelSocialCardOptions`) are on <xref:extensions/bevel-socialcards/reference#options>. They are set in `AddBevelSocialCards`, not here.

> [!NOTE]
> Pagefind search options (`BevelPagefindOptions`) are on <xref:extensions/bevel-pagefind/options>. They are set in `AddBevelPagefind`, not here.

> [!NOTE]
> Structured data options (`BevelStructuredDataOptions`) are on <xref:extensions/bevel-structureddata/setup#options>. They are set in `AddBevelStructuredData`, not here.

## Related

- <xref:extensions/bevel-socialcards/reference>
- <xref:extensions/bevel-pagefind/options>
- <xref:reference/msbuild-properties>
- <xref:reference/cli-and-environment>
- <xref:reference/attributes>
