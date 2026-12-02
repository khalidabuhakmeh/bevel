---
title: Use it
description: Compute excerpts and reading time at build time, render a page with a table of contents, and treat untrusted HTML safely.
order: 3
since: "0.4"
---

Once the package is registered (see <xref:extensions/bevel-markdown/setup>), use it in your records and pages.

## Compute values at build time

Put a processor on a record member. It reads `RawMarkdown` and fills the member.

<<< @/samples/Bevel.SampleBlog/Data/Posts/BlogPost.cs#post-record

Each processor parses the body with your pipeline. See <xref:extensions/bevel-markdown/processors> for the full list.

## Render in a page

Render once, then give the same result to the table of contents and the content:

```razor
@inject IBevelMarkdown Md

@{ var rendered = Md.Render(Post.RawMarkdown, AssetBase); }
<TableOfContents Rendered="rendered" />
<MarkdownContent Rendered="rendered" />
```

<Screenshot Src="/img/bevel-markdown/blog-post.png" Dark="/img/bevel-markdown/blog-post-dark.png" Alt="A blog post page. The header shows the date, one minute read, 173 words and the title. Below it a box titled On this page lists two heading links, followed by the post text." Caption="The sample blog post page. The reading time and word count come from processors, the box is TableOfContents and the text is MarkdownContent." />

Add `@using Bevel.Markdown` to `_Imports.razor`. This sample is `PostPage.razor` in `samples/Bevel.SampleBlog`. For a body with no table of contents, `<MarkdownContent Content="@Post.RawMarkdown" AssetBase="@AssetBase" />` is enough. See <xref:extensions/bevel-markdown/components>.

## Raw HTML and untrusted content

Raw HTML in Markdown passes through by default. That suits content you wrote.

`AllowRawHtml = false` removes raw HTML and replaces `javascript:`, `vbscript:` and unsafe `data:` URLs in links, images and autolinks with `#` (`data:image/*` stays for images, except SVG). It is **not** a full HTML sanitizer. For content from untrusted people, also run the output through a dedicated HTML sanitizer with a URL-scheme allowlist (for example HtmlSanitizer or Ganss.Xss) before you emit it.


## Related

- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/service>
- <xref:extensions/bevel-markdown/processors>
- <xref:extensions/bevel-markdown/components>
