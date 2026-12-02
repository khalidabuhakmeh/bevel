---
title: Set it up
description: Register Bevel.Markdown once for the build-time step and the running app, and configure its options.
order: 2
since: "0.4"
---

Register the package in two places, with one shared method.

## Set it up once

Create one extension method under `Data/` and call it from two places.

```csharp title="Data/SiteMarkdown.cs" nocompile
using Bevel.Markdown;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(
        this IServiceCollection services)
        => services.AddBevelMarkdown(o =>
        {
            o.WordsPerMinute = 220;
        });
}
```

```csharp title="Data/DataStartup.cs" nocompile
using Bevel.Markdown;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddSiteMarkdown();
}
```

```csharp title="Program.cs" nocompile
builder.Services.AddSiteMarkdown();
```

> [!WARNING]
> Add `using Bevel.Markdown;` to every `Data/*.cs` file that uses the package. The build-time step compiles `Data/**/*.cs` on its own and does not see the `using` lines in `_Imports.razor`. Without it the build fails with [[BEVEL074]].

### Why both places

Bevel runs your processors during `dotnet build`, in a service container built from `IBevelDataStartup`. Your pages run in the app, in the container built in `Program.cs`. They are separate. The processors need `AddBevelMarkdown` at build time. The components need it at render time.

Bevel does not run `DataStartup` for the running app, and you may register different things in each. A shared method is a convention that keeps the pipeline the same in both. You can change it. If a registration is missing, you get [[BEVELMD001]] at build time or [[BEVELMD002]] at render time.

### Options from configuration

`AddBevelMarkdown` takes a callback, so you can bind values from configuration. Pass `IConfiguration` into your method:

```csharp nocompile
public static IServiceCollection AddSiteMarkdown(
    this IServiceCollection services,
    IConfiguration config)
    => services.AddBevelMarkdown(o =>
    {
        o.WordsPerMinute =
            config.GetValue("Markdown:WordsPerMinute", 200);
    });
```

Call it with `configuration` from `DataStartup` and `builder.Configuration` from `Program.cs`.

## Options

<OptionsTable For="BevelMarkdownOptions" />

```csharp nocompile
services.AddBevelMarkdown(o =>
    o.Pipeline(b => b.UseEmojiAndSmiley()));
```

Calling `AddBevelMarkdown` twice is safe. Every callback is applied. Each option is documented, with its checks, on <xref:extensions/bevel-markdown/service#bevelmarkdownoptions>.


## Related

- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/usage>
- <xref:content/loaders>
