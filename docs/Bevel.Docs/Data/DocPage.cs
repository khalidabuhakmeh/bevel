using Bevel.Git;
using Bevel.Markdown;
using Bevel.SocialCards;

namespace Bevel.Docs.Data;

/// <summary>One h2/h3 for the "On this page" rail. <see cref="Id" /> is the same id the rendered heading carries.</summary>
public sealed record DocHeading(int Level, string Text, string Id);

/// <summary>A link to another page (previous / next).</summary>
public sealed record DocLink(string Title, string Url);

/// <summary>Values for <see cref="DocPage.Kind" />.</summary>
public static class DocKind
{
    /// <summary><c>Data/Docs/index.md</c>, served at <c>/</c>.</summary>
    public const string Home = "home";

    /// <summary><c>{section}/_index.md</c>, served at <c>/{section}/</c>.</summary>
    public const string Section = "section";

    /// <summary><c>{section}/{folder}/_index.md</c>, served at <c>/{section}/{folder}/</c>.</summary>
    public const string Folder = "folder";

    /// <summary>Any other page, served at <c>/{section}/[{folder}/]{slug}/</c>.</summary>
    public const string Page = "page";
}

/// <summary>
///     One Markdown file under <c>Data/Docs/**</c>. The first block of members comes from the front matter and Bevel;
///     everything after <c>Order</c> is derived at build time by <see cref="DocsBuild" />. URLs are root-relative
///     with a trailing slash and no PathBase (PathBase is applied when links are rendered).
/// </summary>
[DataSource("Docs", "Data/Docs/**/*.md")]
[DependsOn("Diagnostics")]
[DependsOn("Options")]
[PostProcess<DocsBuild>]
public sealed record DocPage(
    string Title,
    string Description,
    string Slug,
    string SourcePath,
    string RawMarkdown,
    int Order = 0,
    string? Since = null,
    string? OgImage = null,
    SocialCardData? Card = null,
    string? Uid = null,
    string? Layout = null,
    bool Expanded = false,
    string? SeoTitle = null,
    bool Nav = true,
    bool NoIndex = false,
    string? Sponsor = null,
    string? Label = null,
    string? LabelTone = null,
    // ---- derived (DocsBuild) ----
    string Kind = DocKind.Page,
    string Section = "",
    string SectionTitle = "",
    string Folder = "",
    string Url = "",
    string EditUrl = "",
    string BodyHtml = "",
    IReadOnlyList<DocHeading>? Toc = null,
    DocLink? Prev = null,
    DocLink? Next = null,
    IReadOnlyList<MarkdownSegment>? Segments = null,
    IReadOnlyList<DocHeading>? Anchors = null,
    DateTimeOffset? Published = null,
    DateTimeOffset? Modified = null,
    int LineOffset = 0,
    IReadOnlyList<GitContributor>? Contributors = null)
{
    /// <summary>Suffix <see cref="HeadTitle" /> adds to every page title that does not already name the brand.</summary>
    public const string TitleSuffix = " — Bevel docs";

    /// <summary>
    ///     The page title for <c>&lt;title&gt;</c>, <c>og:title</c> and <c>twitter:title</c>: front matter <c>seoTitle</c>
    ///     when set, else <see cref="Title" />. The home page uses it as written. Every other page gets
    ///     <see cref="TitleSuffix" />, unless the <c>seoTitle</c> already contains "Bevel" (then it is used as written, so the
    ///     brand is never doubled). The H1, sidebar, breadcrumbs, prev/next links, structured data headline and social
    ///     card text keep <see cref="Title" />.
    /// </summary>
    public string HeadTitle
    {
        get
        {
            var seo = string.IsNullOrWhiteSpace(SeoTitle) ? null : SeoTitle.Trim();
            if (Kind == DocKind.Home) return seo ?? Title;
            if (seo is null) return Title + TitleSuffix;
            return seo.Contains("Bevel", StringComparison.OrdinalIgnoreCase) ? seo : seo + TitleSuffix;
        }
    }

    /// <summary>Route token for the generated social card (<c>/cards/{CardSlug}.png</c>): the page URL with slashes turned into dashes, such as <c>content-rendering-foo</c>.</summary>
    public string CardSlug => Url.Trim('/').Replace('/', '-');
}
