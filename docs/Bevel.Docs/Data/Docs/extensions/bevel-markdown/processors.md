---
title: Processors
description: The member processors in Bevel.Markdown, what each one returns, and how to write your own.
order: 6
since: "0.4"
---

Each processor is a member-level processor. Put it on a member and name the member that holds the Markdown. The setup is in <xref:extensions/bevel-markdown>. `Data/` files need `using Bevel.Markdown;`.

<<< @/samples/Bevel.SampleBlog/Data/Posts/BlogPost.cs#post-record title="Data/Posts/BlogPost.cs"

<OptionsTable For="BevelMarkdownProcessors" />

All of them parse with your configured pipeline. Null input counts as empty.

## What each one returns

- **Excerpt.** The plain text before the `ExcerptMarker` line. With no marker, the first paragraph. If `ExcerptMaxLength` is set, longer text is cut on a word boundary and ends with `…`. The `…` is not counted toward the limit.
- **WordCount.** Words in the plain text. Code is counted. HTML is not. No special handling for languages without spaces.
- **ReadingMinutes.** `max(1, ceil(words / WordsPerMinute))`.
- **Headings.** Every heading in document order, as `MarkdownHeading(Level, Text, Id)`. The ids are the ones the rendered HTML uses, including `-1` suffixes for duplicates.
- **PlainText.** The text without markup. HTML is skipped, image alt text is dropped, whitespace is collapsed. Code is included.
- **FirstImage.** The URL of the first image, as written. It is not rewritten with an asset base. `null` if there is none.

## Write your own

The built-in processors are sealed. You cannot subclass them, and attributes take no arguments, so a different excerpt length per member needs your own processor. Inject `IBevelMarkdown` in the constructor like any other service:

```csharp title="Data/Posts/ShortExcerpt.cs" nocompile
using Bevel.Markdown;

public sealed class ShortExcerpt(IBevelMarkdown markdown)
    : IProcessor<string, string>
{
    public string Process(string body)
        => markdown.Excerpt(body, 120);
}
```

Put it on a member like any built-in processor:

```csharp title="Data/Posts/Post.cs" nocompile
using Bevel.Markdown;

[DataSource("Posts", "./**/*.md")]
public sealed record Post(
    string Title,
    string RawMarkdown,
    [Process<ShortExcerpt>(nameof(RawMarkdown))]
    string Summary = "");
```

<xref:IBevelMarkdown.Render>, <xref:IBevelMarkdown.PlainText>, <xref:IBevelMarkdown.WordCount>, <xref:IBevelMarkdown.ReadingMinutes>, <xref:IBevelMarkdown.Headings>, <xref:IBevelMarkdown.Excerpt> and <xref:IBevelMarkdown.FirstImage> are on the service. See <xref:extensions/bevel-markdown/service>. If `AddBevelMarkdown` is missing at build time, a custom processor fails with the usual [[BEVEL086]] ("requires a service"). The built-in ones fail with [[BEVELMD001]].

For other processor shapes, see <xref:content/processors>.

## Related

- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/service>
- <xref:extensions/bevel-markdown/components>
