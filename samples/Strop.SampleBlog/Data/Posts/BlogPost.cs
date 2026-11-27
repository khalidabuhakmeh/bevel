namespace Strop.SampleBlog.Data;

[StropDataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug,
    string Title,
    [GroupByDate("Archive", GroupPeriod.Month)]
    DateOnly Date,
    string Summary,
    [GroupBy("Tags")] string[] Tags,
    [GroupBy("Categories")] string Category,
    bool Featured,
    [StropReference("Authors")] Author Author,
    string Html,
    string Excerpt,
    int WordCount,
    int ReadingMinutes,
    IReadOnlyList<MarkdownHeading> Headings);
