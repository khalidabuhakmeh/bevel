namespace BevelSite.Data;

// Each Markdown file under Data/Posts is one post. The slug comes from the file name (or the folder name for
// folder posts); the front matter supplies the other fields.
[DataSource("Posts", "./**/*.md", OrderBy = "Date desc, Title")]
[Process<DropDrafts>(Order = -1)]
[Process<PostStats>]
public sealed record BlogPost(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    DateOnly Date,
    string Summary,
    string[] Tags,
    [Reference("Authors")] Author Author,
    string RawMarkdown,
    [Process<FirstParagraph>(nameof(RawMarkdown))] string Excerpt = "",
    int ReadingMinutes = 0,
    bool Draft = false);
