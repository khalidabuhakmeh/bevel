---
title: Options
seoTitle: "BevelOptions reference"
description: Every BevelOptions setting with its type, default and meaning.
order: 3
---

Most sites set a few of these in `AddBevel` to control hosting and export behavior:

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

Each row below shows the type, the default, and what the setting does. Project-file settings live
on <xref:reference/msbuild-properties>.

Use `AddBevel` on the `WebApplicationBuilder`, not on `IServiceCollection`. The builder version makes export mode work.

## Development mode

Whether the site renders live or serves exported files, and whether the dev tools toolbar appears.

<OptionsTable For="BevelOptions" Only="IsDevelopment, DevTools" />

## Output

Where the export goes, how files are laid out, and when it runs.

<OptionsTable For="BevelOptions" Only="OutputPath, OutputStyle, CleanOutputDirectory, ExportOnStart, ExportOutputPath" />

## Pages

How pages are wrapped when they are written.

<OptionsTable For="BevelOptions" Only="DefaultLayout, PrependDoctype" />

## Static assets

Which files from your static folders reach the output.

<OptionsTable For="BevelOptions" Only="CopyStaticAssets, StaticAssetsPath, AssetFolders, ExcludeAssets, Fingerprinting" />

## Hosting and links

Where the exported site will live, so links and absolute URLs come out right.

<OptionsTable For="BevelOptions" Only="PathBase, SiteUrl, RewriteHtmlLinks, TrailingSlash, RedirectToCanonicalSlash" />

## Export run

Speed, logging, and a hook that runs after the files are written.

<OptionsTable For="BevelOptions" Only="ExportParallelism, LogStats, AfterExport" />

## Extension options

Optional packages configure their own options through separate registration calls:

| Feature / Package | Options type | Where documented |
| --- | --- | --- |
| Dev tools | `BevelDevToolsOptions` (`options.DevTools`) | <xref:help/dev-tools#options> |
| Asset fingerprinting | `BevelAssetFingerprintingOptions` (`options.Fingerprinting`) | <xref:pages/links#fingerprint-static-assets> |
| `Bevel.SocialCards` | `BevelSocialCardOptions` | <xref:extensions/bevel-socialcards/reference#options> |
| `Bevel.Pagefind` | `BevelPagefindOptions` | <xref:extensions/bevel-pagefind/options> |
| `Bevel.StructuredData` | `BevelStructuredDataOptions` | <xref:extensions/bevel-structureddata/setup#options> |
| `Bevel.Images` | `BevelImageOptions` | <xref:extensions/bevel-images/setup> |
| `Bevel.Markdown` | `BevelMarkdownOptions` | <xref:extensions/bevel-markdown/service#bevelmarkdownoptions> |

## Related

- <xref:extensions/bevel-socialcards/reference>
- <xref:extensions/bevel-pagefind/options>
- <xref:extensions/bevel-structureddata/setup>
- <xref:extensions/bevel-images/setup>
- <xref:extensions/bevel-markdown/service#bevelmarkdownoptions>
- <xref:extensions/bevel-feeds>
- <xref:reference/msbuild-properties>
- <xref:reference/cli-and-environment>
- <xref:reference/attributes>
