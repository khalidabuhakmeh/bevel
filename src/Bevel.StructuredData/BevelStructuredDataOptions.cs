namespace Bevel.StructuredData;

/// <summary>
///     Site-level options for Bevel.StructuredData. Validated at startup; invalid values fail with BEVEL119.
///     URLs must be absolute http(s) URLs or site-relative paths starting with a single <c>/</c>.
/// </summary>
public sealed class BevelStructuredDataOptions
{
    /// <summary>The WebSite node's <c>name</c>. When <c>null</c>, no WebSite node is emitted.</summary>
    public string? SiteName { get; set; }

    /// <summary>The WebSite node's <c>alternateName</c> (for example a short brand name).</summary>
    public string? SiteAlternateName { get; set; }

    /// <summary>The WebSite node's <c>description</c>. Omitted when <c>null</c>.</summary>
    public string? SiteDescription { get; set; }

    /// <summary>The WebSite node's <c>url</c>. Defaults to the site root (<c>SiteUrl</c> + <c>PathBase</c>) when <c>null</c>.</summary>
    public string? SiteUrl { get; set; }

    /// <summary>The publisher Organization's <c>name</c>. When <c>null</c>, no Organization node is emitted.</summary>
    public string? OrganizationName { get; set; }

    /// <summary>The Organization's <c>url</c>. Defaults to the site root when <c>null</c>.</summary>
    public string? OrganizationUrl { get; set; }

    /// <summary>The Organization's <c>logo</c> image URL (Google recommends one for Organization).</summary>
    public string? OrganizationLogo { get; set; }

    /// <summary>The Organization's <c>sameAs</c> profile URLs (social profiles and similar).</summary>
    public IList<string> OrganizationSameAs { get; set; } = [];

    /// <summary>Emit the site-level nodes (WebSite, Organization) on every page. Default <c>true</c>.</summary>
    public bool IncludeSiteNodesOnEveryPage { get; set; } = true;

    /// <summary>Validate every <c>application/ld+json</c> block in the exported pages after export. Default <c>true</c>.</summary>
    public bool ValidateExport { get; set; } = true;

    /// <summary>
    ///     Optional hook that resolves an image URL for a page item (for example from Bevel.SocialCards). Receives the request
    ///     services and the item; returns an absolute or site-relative URL, or <c>null</c> for no image.
    /// </summary>
    public Func<IServiceProvider, object, string?>? ImageResolver { get; set; }

    /// <summary>Optional BCP 47 language tag (for example <c>en</c> or <c>en-US</c>) written as <c>inLanguage</c>.</summary>
    public string? Language { get; set; }

    /// <summary>
    ///     How advisory (warning) findings are logged. <see cref="StructuredDataDiagnostics.Summary"/> (default) logs one line
    ///     per export and one notice in development; <see cref="StructuredDataDiagnostics.Detailed"/> logs every issue.
    ///     The full list is always written to the report file.
    /// </summary>
    public StructuredDataDiagnostics Diagnostics { get; set; } = StructuredDataDiagnostics.Summary;

    /// <summary>
    ///     Directory for <c>structured-data-report.json</c> and <c>.md</c>, relative to the content root. Default
    ///     <c>obj/bevel</c>. Must resolve inside the content root (BEVEL119 otherwise). Never written into the export output.
    /// </summary>
    public string ReportDirectory { get; set; } = "obj/bevel";
}
