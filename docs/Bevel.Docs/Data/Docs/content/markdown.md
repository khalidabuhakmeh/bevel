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

Bevel reads the front matter and the raw body. It does not turn Markdown into HTML. How you render it is up to you. For a fast start, the optional <xref:extensions/bevel-markdown> package renders it and adds a table of contents, excerpts and reading time. To place live Razor components inside Markdown, see <xref:extensions/bevel-markdown/markdown-components>.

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

Bevel does not render Markdown, and core has no Markdown dependency. You have two choices.

- **Use `Bevel.Markdown`.** An optional package with an opinionated setup: Markdig, GitHub-style heading ids, build-time processors for excerpt, word count and reading time, and `<MarkdownContent>` and `<TableOfContents>` components. See <xref:extensions/bevel-markdown>.
- **Bring your own.** Use Markdig or any other renderer in a component of your own. See <xref:recipes/markdown-extensions>.

```razor title="Pages/PostPage.razor"
@using Bevel.Markdown

<h1>@Post.Title</h1>
<MarkdownContent Content="@Post.RawMarkdown" />

@code {
    [Parameter, EditorRequired]
    public BlogPost Post { get; set; } = default!;
}
```

> [!NOTE]
> **Why it works this way.** Syntax highlighting, extensions and a table of contents are decisions for your site. Bevel core leaves them to you, and the package gives you a starting point.

Bevel does not check slugs by itself. Add `[Unique]` (see <xref:content/required-and-unique>).

## Related

- <xref:content/nested-folders>
- <xref:content/processors>
- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/service>
