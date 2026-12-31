---
title: Host under a sub-path
description: Set PathBase so links and assets work when your site lives at /repo instead of the domain root, live and in an export.
order: 3
since: "0.1"
---

A site at `you.github.io/repo/` breaks every link that starts with `/`. Set a path base once, and Bevel fixes links and assets for you.


```csharp title="Program.cs" nocompile
var builder = WebApplication.CreateBuilder(args);
builder.AddBevel(options =>
{
    options.PathBase = "/repo";
});
```

Set <xref:BevelOptions.PathBase> when the site lives under a sub-path, such as `https://you.github.io/repo/`. Bevel normalizes it to `/segment[/segment]` with no trailing slash. `"/"` and empty mean none. `?`, `#`, `{` and `}` throw.

## What changes, and what does not

Setting `PathBase` prefixes generated links and assets, while exported files stay unprefixed on disk.

<Screenshot Src="/img/deploy/pathbase-rewriting-light.png" Dark="/img/deploy/pathbase-rewriting-dark.png" Alt="Diagram showing how setting options.PathBase to /repo prefixes generated URLs for Links.To, Links.Asset, Bevel.SocialCards, and Bevel.Pagefind while keeping exported files unprefixed at the root of the dist output folder." Caption="Generated links pick up /repo; exported files stay at the root of dist/." />

- **Links change.** `Links.To(...)` returns `/repo/posts/x/`. `Links.Asset("/css/site.css")` returns `/repo/css/site.css`. `Links.Route(...)` also gets the prefix. Absolute URLs are not touched.
- **Export layout does not change.** Files are written at unprefixed paths: `posts/x/index.html`, not `repo/posts/x/index.html`. You upload the output folder so the host serves it at `/repo/`.
- **Rendering sees it.** Pages render with `HttpRequest.PathBase` set to the option, so `NavigationManager` and `<base href>` agree.
- **The option wins** over the request's `PathBase`, so nothing is prefixed twice. If the option is empty, live requests use the request's `PathBase`.

## Set it from the environment

Pass the path base from the environment, so the same code works locally and in CI:

<<< @/samples/Bevel.Conference/Program.cs#pathbase

Then export with the variable set:

```bash title="Terminal"
BEVEL_PATH_BASE=/bevel-conf \
    dotnet run -c Release -- --bevel-build dist
```

You can also pick by environment so `dotnet watch` stays at `"/"` while Release exports use your repository sub-path:

```csharp title="Program.cs" nocompile
builder.AddBevel(o =>
{
    o.PathBase = builder.Environment.IsDevelopment()
        ? ""
        : "/repo";
    o.SiteUrl = "https://you.github.io";
    o.RewriteHtmlLinks = true;
});
```

## Serve live under a sub-path

Bevel never calls `UsePathBase`. When your ASP.NET Core app serves the site under a sub-path, call it yourself, before the Bevel endpoints:

```csharp title="Program.cs" nocompile
var app = builder.Build();
app.UsePathBase("/repo");
app.UseStaticFiles();
app.MapStatic<HomePage>("/");
```

Routing and the exported-file server then see unprefixed paths.

If `PathBase` comes from configuration or `BEVEL_PATH_BASE`, read it from `IOptions<BevelOptions>`:

```csharp title="Program.cs" nocompile
var app = builder.Build();
var opts = app.Services
    .GetRequiredService<IOptions<BevelOptions>>();
if (opts.Value.PathBase.Length > 0)
    app.UsePathBase(opts.Value.PathBase);
app.UseStaticFiles();
app.MapStatic<HomePage>("/");
```

## Fix hand-written links

Hand-written `href="/about"` in your markup is **not** rewritten. Pick one:

- Use `Links`: `href="@(Links.To<AboutPage>())"`.
- Turn on `RewriteHtmlLinks` :since[0.3] for HTML you cannot change, such as Markdown rendered to a `MarkupString`.

Do not reach for `<base href>`. It only affects *relative* URLs such as `href="about"`. A root-relative `href="/about"` ignores it, and it also changes how fragment links (`href="#top"`) resolve, so they point back to the base page.

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.PathBase = "/repo";
    options.RewriteHtmlLinks = true;
});
```

It prefixes root-relative `href`, `src`, `srcset`, `action` and `poster` values in every HTML response. `/content/x/` becomes `/repo/content/x/`. Values already under `/repo`, absolute URLs, `//cdn` URLs, `#fragments` and `mailto:` stay as they are. Call `Links.RewriteHtmlLinks(html)` to rewrite one string. See <xref:pages/links#rewrite-links-in-html-you-cannot-change>.

## Combine with SiteUrl

:since[0.3] `SiteUrl` is the public origin only, and the sub-path is `PathBase`. They work together:

```csharp title="Program.cs" nocompile
builder.AddBevel(o =>
{
    o.SiteUrl = "https://you.github.io";   // scheme, host, port
    o.PathBase = "/repo";                  // sub-path
});
```

`Links.AbsoluteUrl(Links.To(page))` then returns `https://you.github.io/repo/guide/x`.

If you pass `SiteUrl = "https://you.github.io/repo/"`, Bevel ignores the `/repo` part. Set `PathBase` too. Sitemap URLs are built from both.

## Related

- <xref:deploy/github-pages>
- <xref:pages/links>
- <xref:BevelOptions.PathBase>
