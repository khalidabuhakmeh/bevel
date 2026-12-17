---
title: Components in Markdown
description: Let Markdown place live Razor components with a one-line tag. Mark a component with MarkdownComponent and Bevel.Markdown checks tags against that allow-list.
order: 4
since: "0.10"
label: Preview
labelTone: accent
---

Write a self-closing tag alone on a line, and the reader sees a live Razor component instead of the text. The component has to opt in first, so Markdown authors can only reach what you allow.

> [!NOTE]
> **Preview.** This feature is new, and its API (`MarkdownComponentAttribute`, `MarkdownSegment`, `MarkdownComponentSlot`, `ComponentTags` and `MarkdownComponents`) may change before 1.0.

## Mark a component and write the tag

Add `[MarkdownComponent]` to the component. Give each value a `[Parameter]`, and mark the ones an author must set with `[EditorRequired]`:

<Screenshot Src="/img/bevel-markdown/markdown-components-light.png" Dark="/img/bevel-markdown/markdown-components-dark.png" Alt="Pipeline diagram showing a Markdown file with a self-closing PascalCase component tag passing through the MarkdownComponent allow-list registry to render a typed Razor component, alongside a build-time validation branch reporting BEVELMD003 for unknown components, BEVELMD004 for malformed tags, and BEVELMD005 for bad or missing parameters." Caption="Component tags pass through the allow-list and build checks before rendering." />

```razor title="Components/Callout.razor" nocompile
@using Bevel.Markdown
@attribute [MarkdownComponent]

<aside class="callout callout-@Tone">
    <strong>@Title</strong>
    @if (Count > 0) { <span>@Count</span> }
</aside>

@code {
    [Parameter, EditorRequired]
    public string Title { get; set; } = "";
    [Parameter] public int Count { get; set; }
    [Parameter] public CalloutTone Tone { get; set; }
}
```

The tag name is the class name (`Callout`). Pass a name to change it, for example `[MarkdownComponent("Note")]`. The name must be PascalCase: letters and digits, starting with A to Z.

In a Markdown page, write the tag on its own line, at the top level or directly inside a `:::` container, with double-quoted values:

```markdown nocompile
<Callout Title="Heads up" Count="3" Tone="Warning" />
```

The rest of the page renders as usual, and the component appears in place. Render the page with `<MarkdownContent>` or `IBevelMarkdownRenderer.RenderAsync`. See <xref:extensions/bevel-markdown/components>.

Only a block-level, self-closing PascalCase tag alone on its line counts (see [where tags are recognized](#where-tags-are-recognized)). Attribute values are written as `Name="value"` and are HTML-decoded once. Unquoted values, single quotes and bare attributes are not supported.

## How components are found

Bevel.Markdown scans these assemblies, once, the first time the service is used:

- the entry assembly (your app), and
- every assembly you add to `ComponentAssemblies`.

Add the assembly of a Razor class library to use components from it:

```csharp title="Data/SiteMarkdown.cs"
using Bevel.Markdown;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(
        this IServiceCollection services)
        => services.AddBevelMarkdown(o =>
        {
            o.ComponentAssemblies.Add(typeof(HomePage).Assembly);
            o.ScanEntryAssembly = true;
        });
}
```

Set `ScanEntryAssembly = false` to scan only the assemblies you list. Tests do this, because the entry assembly there is the test host. Other referenced assemblies are never scanned.

A registration mistake fails with [[BEVELMD006]]: a class that is not a component, two components with one name, a name that is not PascalCase, or an `[EditorRequired]` parameter of a type Markdown cannot set.

## Parameter types

A tag can set a public `[Parameter]` property of these types, and their nullable forms:

| Type | Written as |
| --- | --- |
| `string` | any text |
| `int`, `long` | `42`, `-7` |
| `double`, `decimal` | `1.5` (always a dot, never the current culture) |
| `bool` | `true` or `false` |
| An enum | a case-sensitive name, such as `Warning`. A number is rejected. |

Values are converted with the invariant culture. A parameter that is `[EditorRequired]` must be present. A parameter that is not one of these types, such as a `RenderFragment`, an object, or one marked `CaptureUnmatchedValues`, cannot be set from Markdown, and a tag that uses it fails with [[BEVELMD005]]. There is no child content: a tag is self-closing.

## Security model

No type is ever looked up from text an author wrote. The tag name is a key in a dictionary built from `[MarkdownComponent]` classes, and only the declared parameters are set. Anything else fails, as shown below.

An unregistered `<Foo>…</Foo>` pair is ordinary HTML, so it passes or is removed as your `AllowRawHtml` setting says. An unregistered self-closing PascalCase tag alone on its line is an error ([[BEVELMD003]]), so a typo never ships as raw text.

The allow-list controls **which** components and **which** parameters an author can use. It does not make parameter **values** safe. Components work when `AllowRawHtml = false` because they do not depend on raw HTML:

```csharp title="Data/SiteMarkdown.cs"
using Bevel.Markdown;

public static class SafeMarkdown
{
    public static IServiceCollection AddSafeMarkdown(
        this IServiceCollection services)
        => services.AddBevelMarkdown(o =>
        {
            o.AllowRawHtml = false;
            o.ComponentAssemblies.Add(typeof(HomePage).Assembly);
        });
}
```

Raw `<div>` blocks are removed and Markdown links with `javascript:` URLs are neutralized, while the component tag still renders. **`AllowRawHtml = false` does not apply to component parameters.**

Parameter values are untrusted author input:

- Razor HTML-encodes text and attribute values, but encoding does not make a `javascript:` or `data:` URL safe in `href` or `src`. `<Link Url="javascript:alert(1)" />` reaches a component that renders `<a href="@Url">` unchanged.
- Encoding does not make a value safe for a side effect, such as a file path, a query or an HTTP call.

So component authors must validate security-sensitive parameters, for example by allowing only `https:`, `http:` and site-relative URLs (see the URL allowlist helper in <xref:recipes/headless-cms>). Only mark components that are safe for Markdown authors to use: no side effects in `OnInitialized`, and no secrets rendered. For content from untrusted people, this feature is not a sandbox. See <xref:extensions/bevel-markdown/usage#raw-html-and-untrusted-content>.

## Write a tag without rendering it

A tag is a component only as a block of its own. To show one as text:

- put it in a **code span**: `` `<Callout Title="x" />` ``
- put it in a **fenced code block**, or an indented one
- write it **inside a paragraph**, a list item or a block quote, because a tag there stays literal HTML or text (see the next section)
- write it in lowercase, because only PascalCase names count

## Where tags are recognized

Tags are recognized as top-level blocks, and directly inside a fenced `:::` custom container such as `::: tabs` or `::: steps`. They are **not** recognized inside list items, block quotes (including `> [!NOTE]` alerts) or indented code. A tag there stays literal HTML or text, as it did before. Place the tag between blocks, with a blank line around it.

## Errors name the file and the line

A bad tag fails with the file and line, so you can click through to it:

```text
Data/Posts/hello.md(9,1): error BEVELMD005: <Callout> sets parameter 'Tone' ...
```

The package renders a Markdown string and knows nothing about where it came from. Pass the file name and the number of lines before the body (for example the front matter):

```csharp title="Services/PostBody.cs"
using Bevel.Markdown;

public sealed class PostBody(IBevelMarkdownRenderer renderer)
{
    public async Task<RenderedMarkdown> RenderAsync(
        string body, CancellationToken ct)
    {
        var options = new BevelMarkdownRenderOptions
        {
            SourceName = "Data/Posts/hello.md",
            LineOffset = 6
        };
        try
        {
            return await renderer.RenderAsync(body, options, ct);
        }
        catch (BevelMarkdownException ex)
        {
            Console.WriteLine($"{ex.Id} {ex.SourceName}:{ex.Line}");
            throw;
        }
    }
}
```

`<MarkdownContent>` has the same two parameters, `SourceName` and `LineOffset`. Without them, the message says "line N of the Markdown body". The exception has `SourceName` and `Line` (file line, `null` when unknown) as well as `Id`.

Problems show up when the page renders and when a static export runs. A failing tag fails the export, so it never ships. The package does not check tags at build time, because the build cannot see your Razor types.

## HTML or segments

`Render` and `RenderAsync` return a <xref:RenderedMarkdown>. For a page with components, it has:

- `Html`: the HTML with every component **removed**. Use it for RSS and feeds, excerpts, search text and anything that cannot run a component.
- `Segments`: the page cut into pieces, alternating HTML and component segments, in order. It is `null` when there are no components.

`<MarkdownContent>` renders `Segments`, so components appear in place. `PlainText`, `Excerpt`, `WordCount` and the other processors ignore component tags and never throw for one.

A segment is plain strings and an int, so it can be stored in a snapshot:

```csharp title="Services/SegmentDump.cs"
using Bevel.Markdown;

public static class SegmentDump
{
    public static IEnumerable<string> Describe(
        RenderedMarkdown rendered)
    {
        foreach (var s in rendered.Segments ?? [])
        {
            if (s.Component is { } name)
            {
                var values = s.Parameters?
                    .Select(p => p.Name) ?? [];
                yield return $"{name} line {s.Line}: "
                    + string.Join(", ", values);
            }
            else
            {
                yield return "html " + s.Html?.Length;
            }
        }
    }
}
```

To render segments yourself, for example behind your own HTML handling, use `<MarkdownComponentSlot Segment="@segment" />`. See <xref:extensions/bevel-markdown/components#markdowncomponentslot>.

## Per-segment prose styling

`ProseClass` wraps each HTML segment in its own `div` and renders embedded components outside it, so a component can be full-bleed while the text keeps typographic styling and its width limit.

```razor
<MarkdownContent Content="@body" ProseClass="prose" />
```

```html
<div class="prose"><p>before</p></div>
<section class="hero">…component…</section>
<div class="prose"><p>after</p></div>
```

With Tailwind Typography, `ProseClass="prose"` keeps `prose` (and its `max-width`) off your components. Whitespace-only segments are skipped.

- `ProseClass` set, `Class` not passed: no outer `div`.
- Both set (`Class="article-body" ProseClass="prose"`): an outer `<div class="article-body">` holds the prose divs and components as direct children.
- `ProseClass` null or empty: unchanged, one `Class` wrapper.

## Limits

- **Where.** Top level and directly inside `:::` containers only. A tag in a list item or block quote stays literal.
- **Headings.** A heading written inside a component is not in `Headings` and not in the table of contents. Only the Markdown headings are.
- **Search.** Pagefind indexes what is in the exported page, so component output inside `data-pagefind-body` is indexed as well.
- **Images and links.** `AssetBase` does not rewrite a component's parameters. Use site-absolute URLs such as `/images/logo.png`.
- **Hot reload.** A new component is found after a restart.
- **Trimming and AOT.** Discovery uses reflection and `DynamicComponent`, so this feature is not trim- or AOT-safe. Plain Markdown rendering does not use it.
- **Render modes.** Components render as static server output. Interactive render modes are not supported.

## Render at prebuild

The recommended pattern is to store the raw Markdown on your record and render it when the page renders, with `<MarkdownContent Content="@page.RawMarkdown" />`. Bevel then sees your components, binds the tags and fails with a clear message.

If you must render at prebuild (the docs site does), the build cannot see your Razor types. Set `ComponentTags = Always`. Bevel then recognizes the tags with an empty registry and keeps them as string segments. You store `Segments` on the record and render them with `MarkdownComponentSlot`, which binds each tag to a component at render or export time.

```csharp title="Data/DocsMarkdown.cs"
using Bevel.Markdown;
using Markdig;
using Markdig.Syntax;

public sealed class PrebuildRender(IBevelMarkdown md)
{
    public (string Html, IReadOnlyList<MarkdownSegment>? Segments)
        Render(string body)
    {
        var document = Markdig.Markdown.Parse(body, md.Pipeline);
        var problems = MarkdownComponents.Problems(document);
        foreach (var problem in problems)
        {
            throw new InvalidOperationException(
                $"{problem.Id} (line {problem.Line}): "
                + problem.Message);
        }

        var html = document.ToHtml(md.Pipeline);
        return MarkdownComponents.Split(document, html);
    }
}
```

Register the pipeline for that host with the mode turned on:

```csharp title="Data/SiteMarkdown.cs"
using Bevel.Markdown;

public static class PrebuildMarkdown
{
    public static IServiceCollection AddPrebuildMarkdown(
        this IServiceCollection services)
        => services.AddBevelMarkdown(o =>
        {
            o.ComponentTags = MarkdownComponentTags.Always;
        });
}
```

`ComponentTags` has three values:

- `Auto` (default): tags are recognized when at least one component is registered. With none, output is exactly what it was before.
- `Always`: tags are recognized with no registry, and binding is deferred to render time.
- `Off`: tags are never recognized.

In `Always` mode, the prebuild catches attribute syntax problems ([[BEVELMD004]]). A name or parameter that is wrong is caught when the segment is bound at render or export ([[BEVELMD003]], [[BEVELMD005]]). The docs site you are reading works this way. See <xref:recipes/docs-site>.

## Diagnostics

| Code | Meaning |
| --- | --- |
| [[BEVELMD003]] | A tag names a component that is not registered. |
| [[BEVELMD004]] | The tag is malformed: not self-closing on one line, or a bad attribute list. |
| [[BEVELMD005]] | An unknown, repeated, missing or unconvertible parameter. |
| [[BEVELMD006]] | A bad `[MarkdownComponent]` registration. |

## Related

- <xref:extensions/bevel-markdown/components>
- <xref:extensions/bevel-markdown/service>
- <xref:extensions/bevel-markdown/usage#raw-html-and-untrusted-content>
- <xref:recipes/markdown-extensions>
