---
title: Set it up
seoTitle: "Set up Bevel.Markdown"
description: Register Bevel.Markdown once for the build-time step and the running app, and configure its options.
order: 2
since: "0.4"
---

Register the package in two places, with one shared method. Create it under `Data/` and call it from both.

<Screenshot Src="/img/content/build-vs-runtime-di-light.png" Dark="/img/content/build-vs-runtime-di-dark.png" Alt="Diagram distinguishing the prebuild DI host in IDataPlugin from the runtime ASP.NET Core DI host in Program.cs." Caption="Register Bevel.Markdown in the host that matches where Markdown rendering runs." />

## Set it up once

The shared method holds the configuration. The sample blog uses this shared helper:

<<< @/samples/Bevel.SampleBlog/Data/SiteMarkdown.cs#site-markdown title="Data/SiteMarkdown.cs"

`DataStartup` calls it for the build-time step:

```csharp title="Data/DataStartup.cs" nocompile
using Bevel.Markdown;

namespace MyBlog.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSiteMarkdown();
    }
}
```

`Program.cs` calls it for the running app:

<<< @/samples/Bevel.SampleBlog/Program.cs#markdown-register title="Program.cs"

> [!WARNING]
> Add `using Bevel.Markdown;` to every `Data/*.cs` file that uses the package. The build-time step compiles
> `Data/**/*.cs` on its own and does not see the `using` lines in `_Imports.razor`. Without it the build fails
> with [[BEVEL074]].

### Why both places

Bevel runs your processors during `dotnet build`, in a service container built from `IBevelDataStartup`. Your pages run
in the app, in the container built in `Program.cs`. They are separate. The processors need `AddBevelMarkdown` at build
time. The components need it at render time.

Bevel does not run `DataStartup` for the running app, and each host may register different services. A shared method is
a convention that keeps the pipeline the same in both. You can change it. If a registration is missing, you
get [[BEVELMD001]] at build time or [[BEVELMD002]] at render time.

### Options from configuration

The callback can bind values from configuration. Pass `IConfiguration` into the shared method and hand it in from both
callers.

```csharp title="Data/SiteMarkdown.cs" nocompile
using Bevel.Markdown;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(
        this IServiceCollection services,
        IConfiguration config)
        => services.AddBevelMarkdown(o =>
        {
            o.WordsPerMinute =
                config.GetValue("Markdown:WordsPerMinute", 200);
        });
}
```

```csharp title="Data/DataStartup.cs" nocompile
public void ConfigureServices(
    IServiceCollection services,
    IConfiguration configuration)
    => services.AddSiteMarkdown(configuration);
```

```csharp title="Program.cs" nocompile
builder.Services.AddSiteMarkdown(builder.Configuration);
```

## Options

<OptionsTable For="BevelMarkdownOptions" />

Set any of them, and add Markdig extensions, in the same callback:

```csharp title="Data/SiteMarkdown.cs" nocompile
using Bevel.Markdown;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(
        this IServiceCollection services)
        => services.AddBevelMarkdown(o =>
        {
            o.WordsPerMinute = 220;
            o.ExcerptMaxLength = 160;
            o.AllowRawHtml = false;
            o.Pipeline(b => b.UseEmojiAndSmiley());
        });
}
```

Calling `AddBevelMarkdown` twice is safe. Every callback is applied. Each option is documented, with its checks,
on <xref:extensions/bevel-markdown/service#bevelmarkdownoptions>.

## Responsive images

If you also register `Bevel.Images`, `![]()` images that `<MarkdownContent>` renders become responsive WebP. No option
here changes; see <xref:extensions/bevel-images/setup#markdown-images>.

## Related

- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/usage>
- <xref:content/loaders>
