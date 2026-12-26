---
title: Use it
seoTitle: "Using Bevel.Markdown in Razor pages"
description: Compute excerpts and reading time at build time, render a page with a table of contents, and treat untrusted HTML safely.
order: 3
since: "0.4"
---

Once the package is registered (see <xref:extensions/bevel-markdown/setup>), use it in your records and pages.

## Compute values at build time

Put a processor on a record member. Each processor reads `RawMarkdown` and populates the member.

<<< @/samples/Bevel.SampleBlog/Data/Posts/BlogPost.cs#post-record

Each processor parses the body with your pipeline. See <xref:extensions/bevel-markdown/processors> for the full list.

## Render in a page

Render once and give the same result to the table of contents and the content, so their heading ids match. Import the
namespace once:

```razor title="_Imports.razor"
@using Bevel.Markdown
```

The markup below comes from `PostPage.razor` in the sample blog:

<<< @/samples/Bevel.SampleBlog/Pages/PostPage.razor#render title="Pages/PostPage.razor"

<Screenshot Src="/img/bevel-markdown/blog-post.png" Dark="/img/bevel-markdown/blog-post-dark.png" Alt="A blog post page. The header shows the date, one minute read, 173 words and the title. Below it a box titled On this page lists two heading links, followed by the post text." Caption="The sample blog post page. The reading time and word count come from processors, the box is TableOfContents and the text is MarkdownContent." />

For a body with no table of contents, one component is enough. See <xref:extensions/bevel-markdown/components>.

```razor title="Pages/PostPage.razor" nocompile
<MarkdownContent Content="@Post.RawMarkdown"
                 AssetBase="@AssetBase" />
```

## Raw HTML and untrusted content

Raw HTML in Markdown passes through by default. That suits content you wrote.

Turn it off in the shared registration method:

```csharp title="Data/SiteMarkdown.cs" nocompile
using Bevel.Markdown;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(
        this IServiceCollection services)
        => services.AddBevelMarkdown(o =>
        {
            o.AllowRawHtml = false;
        });
}
```

`AllowRawHtml = false` removes raw HTML and replaces `javascript:`, `vbscript:` and unsafe `data:` URLs in links, images
and autolinks with `#` (`data:image/*` stays for images, except SVG). `AllowRawHtml = false` is **not** a full HTML sanitizer. For content
from untrusted people, also run the output through a dedicated HTML sanitizer with a URL-scheme allowlist (for example
HtmlSanitizer or Ganss.Xss) before you emit it.

<xref:extensions/bevel-markdown/markdown-components> still work with `AllowRawHtml = false`.
They are not raw HTML: only the components you allow-list can be placed, and their values are typed.
`AllowRawHtml = false` does **not** apply to component parameters, which are untrusted author input: a component must
validate URL and other security-sensitive values itself
(see <xref:extensions/bevel-markdown/markdown-components#security-model>).

## Related

- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/service>
- <xref:extensions/bevel-markdown/processors>
- <xref:extensions/bevel-markdown/components>
