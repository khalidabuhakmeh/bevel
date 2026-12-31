using Bevel.Markdown;

namespace Bevel.Podcast.Data;

// Markdown + front matter. Season links by Number; Guests is an optional reference list.
[DataSource("Episodes", "./*.md", OrderBy = "Number desc")]
[Process<ValidateEpisode>]
public sealed record Episode(
    [Unique(IgnoreCase = true)] string Slug,
    [Unique] int Number,
    string Title,
    [GroupByDate("Archive", GroupPeriod.Year)]
    DateOnly Published,
    int DurationSeconds,
    [Reference("Seasons", Key = "Number", From = "Season")]
    Season Season,
    string Summary,
    string Artwork,
    string AudioFile,
    [GroupBy("Topics")] string[] Topics,
    IReadOnlyList<Chapter> Chapters,
    string RawMarkdown,
    [Reference("Guests", Required = false)]
    IReadOnlyList<Guest>? Guests = null,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))]
    string Excerpt = "",
    [Process<WordCountProcessor>(nameof(RawMarkdown))]
    int WordCount = 0);

public sealed record Chapter(string Timestamp, int Seconds, string Title);
