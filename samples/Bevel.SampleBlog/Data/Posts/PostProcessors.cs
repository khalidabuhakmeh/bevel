using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.SampleBlog.Data;

/// <summary>
///     Sets <c>WordCount</c> and <c>ReadingMinutes</c> at build time from one parse of the Markdown body (no HTML is rendered and nothing is cached).
///     A type-level processor, so both members come from a single pass.
/// </summary>
public sealed class PostStats(IBlogMarkdown markdown, IReadingTimeCalculator time) : IProcessor<BlogPost>
{
    public ProcessResult<BlogPost> Process(BlogPost post)
    {
        var words = markdown.CountWords(post.RawMarkdown);
        return post with { WordCount = words, ReadingMinutes = time.Minutes(words) };
    }
}

/// <summary>
///     Removes drafts (<c>draft: true</c> in the front matter) unless the build-time environment is Development.
///     <c>!IsDevelopment()</c> (not <c>IsProduction()</c>) so Staging and preview builds never publish drafts.
///     Debug builds run build-time code as Development; Release builds run as Production.
/// </summary>
#region drop-drafts
public sealed class DropDrafts(IHostEnvironment env) : IProcessor<BlogPost>
{
    public ProcessResult<BlogPost> Process(BlogPost post)
        => post.Draft && !env.IsDevelopment() ? ProcessResult.Remove : post;
}
#endregion drop-drafts

/// <summary>
///     Member-level processor: <c>Excerpt</c> is the first paragraph of the Markdown as plain text. Member processors
///     run right after binding, before the type-level <c>DropDrafts</c> and <c>PostStats</c>.
/// </summary>
public sealed class FirstParagraph : IProcessor<string, string>
{
    public string Process(string markdown)
    {
        var document = Markdown.Parse(markdown ?? string.Empty);
        var paragraph = document.Descendants<ParagraphBlock>().FirstOrDefault();
        return paragraph?.Inline is null ? string.Empty : PlainText(paragraph.Inline).Trim();
    }

    private static string PlainText(ContainerInline container)
    {
        var text = new System.Text.StringBuilder();
        foreach (var inline in container)
            switch (inline)
            {
                case LiteralInline literal: text.Append(literal.Content.ToString()); break;
                case CodeInline code: text.Append(code.Content); break;
                case LineBreakInline: text.Append(' '); break;
                case ContainerInline nested: text.Append(PlainText(nested)); break; // emphasis, links
            }

        return text.ToString();
    }
}
