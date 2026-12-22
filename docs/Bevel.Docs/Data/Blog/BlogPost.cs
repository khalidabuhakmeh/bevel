using Bevel.Markdown;
using Bevel.SocialCards;

namespace Bevel.Docs.Data;

/// <summary>
///     One Markdown post under <c>Data/Blog/**</c>. Front matter fields come first; derived fields are populated at
///     build time by <see cref="BlogBuild" />. Posts with a future <see cref="Date" /> or <see cref="Draft" /> set to
///     <c>true</c> are hidden from production exports and feeds until their publish date arrives.
/// </summary>
[DataSource("Blog", "Data/Blog/**/*.md")]
[DependsOn("Docs")]
[DependsOn("Diagnostics")]
[DependsOn("Options")]
[PostProcess<BlogBuild>]
public sealed record BlogPost(
    string Title,
    string Description,
    DateOnly Date,
    string Slug,
    string SourcePath,
    string RawMarkdown,
    string? Author = null,
    string? AuthorUrl = null,
    IReadOnlyList<string>? Tags = null,
    string? SeoTitle = null,
    string? OgImage = null,
    SocialCardData? Card = null,
    string? Sponsor = null,
    bool Draft = false,
    DateOnly? Updated = null,
    // ---- derived (BlogBuild) ----
    string Url = "",
    string EditUrl = "",
    string BodyHtml = "",
    IReadOnlyList<DocHeading>? Toc = null,
    IReadOnlyList<MarkdownSegment>? Segments = null,
    int LineOffset = 0,
    int ReadMinutes = 1,
    DateTimeOffset? Modified = null)
{
    public const string TitleSuffix = " — Bevel Blog";
    public const string DefaultAuthor = "Khalid Abuhakmeh";
    public const string DefaultAuthorUrl = "https://khalidabuhakmeh.com";

    /// <summary>Title for <c>&lt;title&gt;</c>, <c>og:title</c>, and <c>twitter:title</c>.</summary>
    public string HeadTitle
    {
        get
        {
            var seo = string.IsNullOrWhiteSpace(SeoTitle) ? null : SeoTitle.Trim();
            if (seo is null) return Title + TitleSuffix;
            return seo.Contains("Bevel", StringComparison.OrdinalIgnoreCase) ? seo : seo + TitleSuffix;
        }
    }

    /// <summary>Route token for the generated social card (<c>/cards/{CardSlug}.png</c>).</summary>
    public string CardSlug => $"blog-{Slug}";

    public string AuthorName => string.IsNullOrWhiteSpace(Author) ? DefaultAuthor : Author.Trim();

    public string AuthorHref => string.IsNullOrWhiteSpace(AuthorUrl) ? DefaultAuthorUrl : AuthorUrl.Trim();

    public IReadOnlyList<string> TagList => Tags ?? [];

    public DateTimeOffset PublishedUtc => new(Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

    public DateTimeOffset ModifiedUtc
    {
        get
        {
            if (Updated is { } u)
                return new DateTimeOffset(u.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            return Modified is { } m && m > PublishedUtc ? m : PublishedUtc;
        }
    }
}
