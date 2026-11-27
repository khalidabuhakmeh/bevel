namespace Strop.SampleBlog.Data;

[StropDataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug,
    string Title,
    DateOnly Date,
    string Summary,
    string[] Tags,
    bool Featured,
    [StropReference("Authors")] Author Author,
    string Html,
    string Excerpt,
    int WordCount,
    int ReadingMinutes,
    IReadOnlyList<MarkdownHeading> Headings);
