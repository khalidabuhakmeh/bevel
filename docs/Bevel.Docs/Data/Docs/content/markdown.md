---
title: Markdown
description: Bind Markdown front matter and the raw body to a record, then render it with the Markdown library you choose.
order: 2
since: "0.1"
---

Markdown is the usual shape for posts and docs. Bevel binds the front matter to your record and hands you the body as a string, so you choose how to render it.


```csharp
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug,
    string Title,
    DateOnly Date,
    string Summary,
    string RawMarkdown);
```

```markdown title="Data/Posts/hello.md"
---
title: Hello
date: 2026-01-05
summary: My first post.
---
Body text in **Markdown**.
```

Bevel binds the front matter to your record and gives you the body as `RawMarkdown`. Add <xref:extensions/bevel-markdown> to render it with `<MarkdownContent>`, tables of contents, excerpts and reading time, or render `RawMarkdown` with your own Markdown library. To place live Razor components inside Markdown, see <xref:extensions/bevel-markdown/markdown-components>.

## What Bevel fills in

Besides the front matter, Bevel fills these members. Declare only the ones you need.

| Member | Value |
| --- | --- |
| `Slug` | The file name without extension, or `slug:` in the front matter. |
| `SourcePath` | The file's path, relative to the wildcard root. |
| `RawMarkdown` | The body without the front matter. |

Matching ignores case. Document fields win, except `Slug`.

- The front matter sits between `---` lines (trailing spaces or tabs are allowed). The closing line may be the last line, with no newline after it.
- `RawMarkdown` and front matter are always LF, whatever the file uses. Slugs are NFC-normalized (not lowercased). Output is the same on every OS.
- Front matter keys that match no member are ignored.
- For `index.md` below the root, the slug is the folder name. See <xref:content/nested-folders>.
- To drop drafts, see <xref:content/drafts>.

> [!WARNING]
> If a record declares `Html`, `Excerpt`, `WordCount`, `ReadingMinutes` or `Headings`, the build fails with [[BEVEL080]]. It does not fail if the front matter supplies that key, the member has a member-level `[Process]`, or the type has a record-level `[Process]`. To compute such a value, use a <xref:content/processors> (`Bevel.Markdown` has ready-made ones).

## Render the body

Pick the approach that fits your site:

- **Use `Bevel.Markdown` (fastest).** Adds `<MarkdownContent>`, `<TableOfContents>`, GitHub-style heading IDs, and build-time processors for excerpts, word count, and reading time. See <xref:extensions/bevel-markdown>.
- **Bring your own renderer.** Pass `Post.RawMarkdown` to Markdig or any other library in your own component or processor. See <xref:recipes/markdown-extensions>.

```razor title="Pages/PostPage.razor"
@using Bevel.Markdown

<h1>@Post.Title</h1>
<MarkdownContent Content="@Post.RawMarkdown" />

@code {
    [Parameter, EditorRequired]
    public BlogPost Post { get; set; } = default!;
}
```

Add `[Unique(IgnoreCase = true)]` on `Slug` if you want the build to catch duplicate slugs (see <xref:content/required-and-unique>).

## Related

- <xref:content/nested-folders>
- <xref:content/processors>
- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/service>
