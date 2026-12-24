---
title: Markdown
description: Bind Markdown front matter and the raw body to a record, then render it with the Markdown library you choose.
order: 2
since: "0.1"
---

Markdown is the standard format for posts and docs. Bevel binds the YAML front matter to your record and passes the body as `RawMarkdown`, so you choose how to render it.

```csharp title="Data/Posts/BlogPost.cs"
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    [Unique(IgnoreCase = true)] string Slug,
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

Adding `[Unique(IgnoreCase = true)]` on `Slug` fails the build if two files share a slug (see <xref:content/required-and-unique>).

<Screenshot Src="/img/content/markdown-binding-light.png" Dark="/img/content/markdown-binding-dark.png" Alt="Diagram mapping YAML front matter keys and Markdown body text in Data/Posts/hello.md directly to Title, Date, Tags, RawMarkdown, and filename-derived Slug properties on Post." Caption="Front matter keys bind to matching C# properties while the body fills RawMarkdown." />

## What Bevel fills in

Besides front matter keys, Bevel populates these built-in members when your record declares them:

| Member | Value |
| --- | --- |
| `Slug` | Front matter `slug:` if present; otherwise the file name without extension (or folder name for a nested `index.md`). |
| `SourcePath` | The file's path relative to the wildcard root, with `/` separators. |
| `RawMarkdown` | The Markdown body below the closing `---` line. |

Property matching ignores case. If a front matter key shares a name with `SourcePath` or `RawMarkdown`, Bevel's computed value wins. For `Slug`, front matter `slug:` overrides the file name.

- Front matter sits between `---` lines (trailing spaces or tabs are allowed, and the closing line may end at EOF).
- Line endings are normalized to `\n` and slugs use Unicode NFC normalization (case is preserved), so output matches across Windows, macOS, and Linux.
- Unknown front matter keys are ignored.
- For nested folders and `index.md`, see <xref:content/nested-folders>. To hide drafts, see <xref:content/drafts>.

> [!WARNING]
> Declaring `Html`, `Excerpt`, `WordCount`, `ReadingMinutes`, or `Headings` fails the build with [[BEVEL080]] unless front matter supplies that key, the member has `[Process]`, or the record has `[Process]`. Use <xref:content/processors> (or the ready-made ones in <xref:extensions/bevel-markdown>) to compute them.

## Render the body

Pick the approach that fits your site:

- **Use `Bevel.Markdown` (fastest).** Adds `<MarkdownContent>`, `<TableOfContents>`, GitHub-style heading IDs, and build-time processors for excerpts, word count, and reading time. Install it and call `AddBevelMarkdown()` as shown in <xref:extensions/bevel-markdown/setup>.
- **Bring your own renderer.** Pass `Post.RawMarkdown` to Markdig or any other library inside your own component or processor. See <xref:recipes/markdown-extensions>.

```razor title="Pages/PostPage.razor"
@using Bevel.Markdown

<h1>@Post.Title</h1>
<MarkdownContent Content="@Post.RawMarkdown" />

@code {
    [Parameter, EditorRequired]
    public BlogPost Post { get; set; } = default!;
}
```

## Related

- <xref:content/nested-folders>
- <xref:content/processors>
- <xref:extensions/bevel-markdown>
- <xref:extensions/bevel-markdown/service>
