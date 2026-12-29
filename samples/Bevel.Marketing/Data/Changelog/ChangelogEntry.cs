using Bevel.Markdown;

namespace Bevel.Marketing.Data;

[DataSource("Changelog", "./*.md", OrderBy = "ReleaseDate desc")]
[Process<ValidateChangelog>]
public sealed record ChangelogEntry(
    [Unique(IgnoreCase = true)] string Slug,
    string Version,
    string Title,
    DateOnly ReleaseDate,
    [GroupBy("Areas")] string Area,
    string Summary,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "")
{
    public string FullTitle => $"{Version} — {Title}";
}
