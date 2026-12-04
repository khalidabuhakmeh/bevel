---
title: Options
description: Every BevelOptions setting with its type, default and meaning.
order: 1
---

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

<OptionsTable For="BevelOptions" />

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
