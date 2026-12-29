using Bevel.Markdown;

namespace Bevel.Band.Data;

public sealed class ValidateRelease(IHostEnvironment env) : IProcessor<Release>
{
    public ProcessResult<Release> Process(Release r)
    {
        var coverDisk = Path.Combine(env.ContentRootPath, "wwwroot", r.CoverImage.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(coverDisk))
            throw new InvalidOperationException($"Release '{r.Slug}': missing sleeve '{coverDisk}'.");
        var audioDisk = Path.Combine(env.ContentRootPath, "wwwroot", r.AudioPreview.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(audioDisk))
            throw new InvalidOperationException($"Release '{r.Slug}': missing audio '{audioDisk}'.");
        return r;
    }
}

[DataSource("Releases", "./*.md", OrderBy = "Featured desc, ReleaseDate desc")]
[Process<ValidateRelease>]
public sealed record Release(
    [Unique(IgnoreCase = true)] string Slug,
    [Unique(IgnoreCase = true)] string CatalogNumber,
    string Title,
    [GroupBy("Formats")] string Format,
    int Year,
    DateOnly ReleaseDate,
    string Label,
    string RuntimeDisplay,
    string AudioPreview,
    bool Featured,
    string Summary,
    IReadOnlyList<TrackEntry> Tracks,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "")
{
    public string CoverImage => $"/img/releases/{Slug}.jpg";
}

public sealed record TrackEntry(int Number, string Title, string Duration);
