namespace Bevel.Docs.Data;

/// <summary>
///     One BEVELnnn build diagnostic, from <c>Data/Diagnostics/diagnostics.yml</c>. <see cref="Summary" /> is one plain line;
///     <see cref="Meaning" /> and <see cref="Fix" /> are Markdown (rendered through the docs pipeline); <see cref="Example" /> is
///     the build output line; <see cref="Related" /> are xref uids (pages or other codes).
/// </summary>
[DataSource("Diagnostics", "Data/Diagnostics/diagnostics.yml")]
public sealed record DiagnosticEntry(
    string Code,
    string Severity,
    string Title,
    string Summary,
    string Meaning,
    string Example,
    string Fix,
    IReadOnlyList<string> Related,
    string Since)
{
    /// <summary>The page slug and anchor-friendly id: <c>bevel012</c>.</summary>
    public string Slug => Code.ToLowerInvariant();

    /// <summary>Root-relative page URL: <c>/reference/diagnostics/bevel012/</c>.</summary>
    public string Url => $"/reference/diagnostics/{Slug}/";
}
