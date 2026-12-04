namespace Bevel.StructuredData;

/// <summary>How much per-issue output Bevel.StructuredData writes to the log for advisory (warning) findings.</summary>
public enum StructuredDataDiagnostics
{
    /// <summary>
    ///     Default. One summary line per export (and one notice in development); each issue is logged at Debug only.
    ///     The full list is in the report file. Errors are always logged individually.
    /// </summary>
    Summary,

    /// <summary>Every advisory issue is logged at Warning level, as well as being added to the report.</summary>
    Detailed,
}

/// <summary>
///     Read-only access to the structured-data findings (Google guidance recommendations and errors) collected by the
///     running app. Register-once singleton; resolve it from DI. Intended for tooling such as a future Bevel development
///     page, which can show <see cref="GetSnapshot"/> alongside the build info. Contains only sanitized values: routes,
///     codes, node <c>@id</c>s, property names and documentation links, never content values.
/// </summary>
public interface IStructuredDataReport
{
    /// <summary>Returns an immutable copy of the current findings. Safe to call from any thread.</summary>
    StructuredDataReportSnapshot GetSnapshot();
}

/// <summary>An immutable point-in-time copy of the findings.</summary>
/// <param name="GeneratedAt">When this snapshot was taken (UTC).</param>
/// <param name="CheckedOn">The date (yyyy-MM-dd) the built-in Google guidance was last checked.</param>
/// <param name="Pages">Pages with at least one finding, ordered by route.</param>
public sealed record StructuredDataReportSnapshot(
    DateTimeOffset GeneratedAt, string CheckedOn, IReadOnlyList<StructuredDataReportPage> Pages);

/// <summary>The findings for one page.</summary>
/// <param name="Route">The page route (live) or exported file path (export), sanitized.</param>
/// <param name="Issues">The page's findings, de-duplicated.</param>
public sealed record StructuredDataReportPage(string Route, IReadOnlyList<StructuredDataReportIssue> Issues);

/// <summary>One finding. All text is sanitized; none comes from content values.</summary>
/// <param name="Code">Diagnostic code such as <c>BEVEL121</c>.</param>
/// <param name="Severity"><c>warning</c> (a recommendation) or <c>error</c>.</param>
/// <param name="NodeId">The node's <c>@id</c> (credentials redacted, truncated), or <c>null</c>.</param>
/// <param name="NodeType">The schema.org type the finding is about, such as <c>Article</c>.</param>
/// <param name="Property">The property involved, such as <c>image</c>, or <c>null</c>.</param>
/// <param name="Message">A fixed-phrase message naming the property and node only.</param>
/// <param name="DocUrl">Documentation link for the guidance.</param>
public sealed record StructuredDataReportIssue(
    string Code, string Severity, string? NodeId, string? NodeType, string? Property, string Message, string? DocUrl);
