using Bevel.Markdown;

namespace Bevel.Band.Data;

/// <summary>Fails the build if a release is missing its sleeve image or WAV audio preview under wwwroot.</summary>
public sealed class ValidateRelease(IHostEnvironment env) : IProcessor<Release>
{
    public ProcessResult<Release> Process(Release release)
    {
        var coverPath = Path.Combine(env.ContentRootPath, "wwwroot", release.CoverImage.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(coverPath))
            throw new InvalidOperationException($"Release '{release.Slug}': missing sleeve '{coverPath}'.");
        var audioPath = Path.Combine(env.ContentRootPath, "wwwroot", release.AudioPreview.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(audioPath))
            throw new InvalidOperationException($"Release '{release.Slug}': missing audio '{audioPath}'.");
        return release;
    }
}

// Markdown + front matter. Format groups releases into /formats/{Slug} pages.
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
