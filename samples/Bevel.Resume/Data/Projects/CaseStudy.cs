using Bevel.Markdown;

namespace Bevel.Resume.Data;

// Markdown + front matter. Optional roleId links to Roles by Slug; Skills feeds /skills/{Slug}.
[DataSource("Projects", "./*.md", OrderBy = "Order, Title")]
public sealed record CaseStudy(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    string Year,
    string Metric,
    string Summary,
    int Order,
    [GroupBy("Skills")] string[] Skills,
    [GroupByFlag("Featured", "Featured", "Archive")] bool Featured,
    string RawMarkdown,
    [Reference("Roles", Key = "Slug", Required = false)] Role? Role = null,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "",
    [Process<WordCountProcessor>(nameof(RawMarkdown))] int WordCount = 0,
    [Process<ReadingMinutesProcessor>(nameof(RawMarkdown))] int ReadingMinutes = 0);
