---
title: Service
description: IBevelMarkdown, BevelMarkdownOptions, AddBevelMarkdown, RenderedMarkdown, MarkdownHeading and BevelMarkdownException, member by member.
order: 7
since: "0.4"
---

Reach for `IBevelMarkdown` when a component, processor or route needs to render Markdown itself. This page lists every
member and option.

```razor title="Pages/PostPage.razor" nocompile
@using Bevel.Markdown
@inject IBevelMarkdown Md

@code {
    [Parameter] public Post Post { get; set; } = default!;

    string Html => Md.Render(Post.RawMarkdown, "/posts").Html;
    int Minutes => Md.ReadingMinutes(Post.RawMarkdown);
}
```

`IBevelMarkdown` is the service behind the processors and components of the optional `Bevel.Markdown` package. Bevel
core does not use it. You use it when you want Markdown work in your own code: a component, a processor or a route.
Setup is in <xref:extensions/bevel-markdown>. The namespace is `Bevel.Markdown`.

All methods use the pipeline you configure with `AddBevelMarkdown`. A `null` Markdown string counts as empty, so no
method throws for missing text.

## Register it

<<< @/samples/Bevel.SampleBlog/Data/SiteMarkdown.cs#site-markdown title="Data/SiteMarkdown.cs"

Call it from both containers:

<<< @/samples/Bevel.SampleBlog/Data/DataStartup.cs#data-startup title="Data/DataStartup.cs"

<<< @/samples/Bevel.SampleBlog/Program.cs#markdown-register title="Program.cs"

`AddBevelMarkdown(this IServiceCollection services, Action<BevelMarkdownOptions>? configure = null)` returns the same
`IServiceCollection`.

- It registers `IBevelMarkdown` as a singleton. The options and the Markdig pipeline are built once, the first time the
  service is resolved.
- You can call it more than once, for example from a shared method and from a feature. There is still one registration.
  Every `configure` callback runs, in the order you registered them.
- Call it in `IBevelDataStartup.ConfigureServices` for processors, and in `Program.cs` for components.
  See <xref:extensions/bevel-markdown/setup#why-both-places>.

Options are read when the service is first resolved. A change after that has no effect.

## IBevelMarkdown

<OptionsTable For="IBevelMarkdown" />

### Render

`Render(markdown, assetBase)` parses once and gives you the HTML and the headings together. The ids in `Headings` are
the IDs in `Html`, so a table of contents built from them always links to real anchors.

When `assetBase` is not empty, relative link and image URLs get it as a prefix. A trailing `/` on the base is ignored.
Absolute URLs, `/rooted` paths, `#anchors` and URLs with a scheme are left alone. The exact rules are
on <xref:extensions/bevel-markdown/components#assetbase>.

```csharp title="Services/Example.cs" nocompile
using Bevel.Markdown;

public sealed class Example(IBevelMarkdown md)
{
    public string Logo()
    {
        var rendered = md.Render(
            "![Logo](logo.png)", "/posts/hello");
        // Html contains <img src="/posts/hello/logo.png" ...>
        return rendered.Html;
    }
}
```

`Render` returns a <xref:RenderedMarkdown.Html> and <xref:RenderedMarkdown.Headings> pair. Empty input gives empty HTML
and no headings. `Render` is synchronous and **never optimizes images**, so use it where there is no render scope
(prebuild processors, excerpts, plain text). For the HTML a page shows, with `Bevel.Images` responsive images included,
use `IBevelMarkdownRenderer`:

```csharp title="Services/Example.cs" nocompile
using Bevel.Markdown;

public sealed class Example(IBevelMarkdownRenderer renderer)
{
    public async Task<string> BodyAsync(
        string markdown, CancellationToken ct)
    {
        var rendered = await renderer.RenderAsync(
            markdown,
            new BevelMarkdownRenderOptions
            {
                AssetBase = "/posts/hello"
            },
            ct);
        // Same HTML as <MarkdownContent>: <picture> images,
        // marked <img> tags, asset base.
        return rendered.Html;
    }
}
```

`IBevelMarkdownRenderer` is **scoped**, while `IBevelMarkdown` is a singleton. Preparing images records variants against
one render or export scope, so the service that does it has to be scoped. While a static export is running, calling
`RenderAsync` from a scope that is neither part of the export nor the request scope of a live HTTP request throws
`InvalidOperationException` when an image would need optimizing, rather than record variants that nothing exports. A live
request scope registers dev variants even then. With no export running (dev serving, tests), variants are registered for
the dev server. Without `Bevel.Images`, it returns what `Render` returns.
See <xref:extensions/bevel-images/setup#markdown-images>.

`BevelMarkdownRenderOptions` also has `SourceName` and `LineOffset` (preview). They put the file name and the real file
line in the message of a bad component tag, for example `Data/Posts/a.md(9,1): error BEVELMD005: …`. The result's
`Segments` holds the page cut into HTML and component pieces when the Markdown has `[MarkdownComponent]` tags.
See <xref:extensions/bevel-markdown/markdown-components>.

### Excerpt

`Excerpt` returns plain text, not HTML. It picks the text in this order:

1. All text before `ExcerptMarker`, if the marker is in the body.
2. Otherwise the first paragraph.
3. Otherwise an empty string.

The limit is the `maxLength` you pass, or `ExcerptMaxLength` when you call the one-argument overload. Text over the
limit is cut at the last space before it, and `…` is added. The `…` does not count toward the limit, so a result can be
one character longer than `maxLength`. A `maxLength` of zero or less throws `ArgumentOutOfRangeException`. Passing
`null` to the overload means no limit.

An overload with its own limit is handy in a custom processor or a template that wants a shorter teaser than the
default:

```csharp title="Data/Posts/ShortExcerpt.cs" nocompile
using Bevel.Markdown;

public sealed class ShortExcerpt(IBevelMarkdown md)
    : IProcessor<string, string>
{
    public string Process(string body) => md.Excerpt(body, 120);
}
```

### WordCount and ReadingMinutes

`WordCount` counts whitespace-separated words in `PlainText`. Code blocks count. HTML does not. Languages written
without spaces are not handled specially.

`ReadingMinutes` is `max(1, ceil(words / WordsPerMinute))`. An empty body still gives `1`. The `int` overload skips the
parse when you already have a count. A negative count acts as `0`.

```razor title="Pages/PostPage.razor" nocompile
@inject IBevelMarkdown Md

@code {
    [Parameter] public Post Post { get; set; } = default!;

    int Minutes =>
        Md.ReadingMinutes(Md.WordCount(Post.RawMarkdown));
}
```

### Headings and PlainText

`Headings` lists every heading in document order as a <xref:MarkdownHeading.Id> with its level and text. Duplicates get
the usual `-1`, `-2` suffixes, exactly as in the rendered HTML. The text is plain: markup inside a heading is dropped.

`PlainText` skips HTML, drops image alt text, collapses whitespace and keeps code.

### FirstImage

`FirstImage` returns the URL of the first image exactly as you wrote it. Bevel.Markdown does not prefix `FirstImage` with an asset base. It
returns `null` when there is no image.

With `AllowRawHtml = false`, images with an unsafe URL (`javascript:`, `vbscript:`, or a `data:` URL that is not an
image) are skipped, and the next image is returned.
See <xref:extensions/bevel-markdown/usage#raw-html-and-untrusted-content>.

### Pipeline

`Pipeline` is the Markdig `MarkdownPipeline` the service uses. Use it when you need Markdig itself and want the same
extensions and heading IDs as the rest of the site:

```csharp title="Services/MarkdigExample.cs" nocompile
using Bevel.Markdown;

public sealed class MarkdigExample(IBevelMarkdown md)
{
    public string Html(string body)
    {
        var document = Markdig.Markdown.Parse(body, md.Pipeline);
        return Markdig.Markdown.ToHtml(body, md.Pipeline);
    }
}
```

Do not mutate the shared pipeline instance. To add extensions, use <xref:BevelMarkdownOptions.Pipeline> when you register.

### Lifetime and threads

The service is a singleton safe to call concurrently from components and processors. The service keeps
a small cache of recently parsed documents so several processors on one body parse the document once. The cache holds
parse trees only and never mutates the cached trees, and `Render` always parses fresh.

## Example output

The snippet below shows actual output from `IBevelMarkdown.Render`, run against a short body with `ExcerptMaxLength = 60` and `assetBase` set to
`/posts/hello`.

```markdown title="Input"
Bevel turns files into pages. Writing is the easy part.

<!--more-->

## Install

Run `dotnet add package Bevel`.

![Logo](logo.png)

## Install

Done.
```

```html title="Render(...).Html"
<p>Bevel turns files into pages. Writing is the easy part.</p>
<!--more-->
<h2 id="install">Install</h2>
<p>Run <code>dotnet add package Bevel</code>.</p>
<p><img src="/posts/hello/logo.png" alt="Logo"/></p>
<h2 id="install-1">Install</h2>
<p>Done.</p>
```

```text title="Render(...).Headings"
MarkdownHeading { Level = 2, Text = Install, Id = install }
MarkdownHeading { Level = 2, Text = Install, Id = install-1 }
```

```text title="Other members"
Excerpt        = Bevel turns files into pages. Writing is the easy part.
WordCount      = 18
ReadingMinutes = 1
FirstImage     = logo.png
```

The marker stops the excerpt, the repeated heading gets `install-1`, the image gets the asset base, and `FirstImage`
returns the URL as written. With no marker and a longer first paragraph, the same limit gives
`One two three four five six seven eight nine ten eleven…`. The `…` is added after the cut.

## BevelMarkdownOptions

You set these in the callback you pass to `AddBevelMarkdown`.

<OptionsTable For="BevelMarkdownOptions" />

Setting `WordsPerMinute` or `ExcerptMaxLength` to zero or less throws `ArgumentOutOfRangeException` right away, in your
callback. `ExcerptMaxLength = null` is allowed.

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
            o.Pipeline(b => b.UseEmojiAndSmiley());
        });
}
```

`Pipeline` callbacks run in the order you add them, after `UseDefaults`. `AllowRawHtml = false` is applied last, so no
callback can turn raw HTML back on.

## RenderedMarkdown

The record returned by `Render`. Pass it to `<TableOfContents>` and `<MarkdownContent>` so the page parses once.
See <xref:extensions/bevel-markdown/components>.

<OptionsTable For="RenderedMarkdown" />

## MarkdownHeading

A heading record returned by both `Headings` and `HeadingsProcessor`.

<OptionsTable For="MarkdownHeading" />

## BevelMarkdownException

Thrown when a registration is missing, or a Markdown component tag is bad. The exception carries `Message` and an `Id` you
can read in a `catch`. A component error also has `SourceName` and `Line` (preview). The codes are [[BEVELMD001]]
(missing at build time), [[BEVELMD002]] (missing at render time) and, for components, [[BEVELMD003]] to [[BEVELMD006]].

<OptionsTable For="BevelMarkdownException" />

## Related

- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/processors>
- <xref:extensions/bevel-markdown/components>
- <xref:extensions/bevel-markdown/markdown-components>
- <xref:recipes/blog>
