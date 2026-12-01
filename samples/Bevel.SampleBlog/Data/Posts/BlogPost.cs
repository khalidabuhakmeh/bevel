using Bevel.Markdown;

namespace Bevel.SampleBlog.Data;

#region post-record
[DataSource("Posts", "./**/*.md", OrderBy = "Date desc, Title")]
[Process<DropDrafts>(Order = -1)]
public sealed record BlogPost(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    [GroupByDate("Archive", GroupPeriod.Month)]
    DateOnly Date,
    string Summary,
    [GroupBy("Tags")] string[] Tags,
    [GroupBy("Categories")] string Category,
    bool Featured,
    [Reference("Authors")] Author Author,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))]
    string Excerpt = "",
    // Optional list reference: front matter `contributors: [ada]`; absent means null (see PostPage).
    [Reference("Authors", Required = false)]
    IReadOnlyList<Author>? Contributors = null,
    [Process<WordCountProcessor>(nameof(RawMarkdown))]
    int WordCount = 0,
    [Process<ReadingMinutesProcessor>(nameof(RawMarkdown))]
    int ReadingMinutes = 0,
    bool Draft = false);
#endregion post-record
