using Bevel.Markdown;

namespace Bevel.Resume.Data;

[DataSource("Roles", "./*.md", OrderBy = "StartDate desc")]
[Process<ValidateRole>]
public sealed record Role(
    [Unique(IgnoreCase = true)] string Slug,
    string Company,
    string Title,
    string Period,
    [GroupByDate("Timeline", GroupPeriod.Year)]
    DateOnly StartDate,
    string Location,
    string Summary,
    bool Current,
    IReadOnlyList<string> Highlights,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))]
    string Excerpt = "");
