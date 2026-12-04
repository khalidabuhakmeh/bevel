using Microsoft.Extensions.Logging;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     Diagnostic codes BEVEL118–BEVEL124, message formatting and log events. Catalog:
///     <c>docs/Bevel.Docs/Data/Diagnostics/diagnostics.yml</c>.
/// </summary>
internal static class Diagnostics
{
    /// <summary><c>BevelOptions.SiteUrl</c> is not set, so absolute <c>@id</c>s cannot be built (error in export; warning otherwise).</summary>
    public const string SiteUrlMissing = "BEVEL118";

    /// <summary>A configured or node URL is not an absolute http(s) URL or a site-relative path (error).</summary>
    public const string InvalidUrl = "BEVEL119";

    /// <summary>A node is malformed, such as a breadcrumb with fewer than two items or an Event without startDate or location (error).</summary>
    public const string MalformedNode = "BEVEL120";

    /// <summary>A Google-recommended property is missing (warning).</summary>
    public const string MissingRecommended = "BEVEL121";

    /// <summary>The same <c>@id</c> appears with conflicting content in one page graph (error).</summary>
    public const string DuplicateId = "BEVEL122";

    /// <summary>Invalid or unsafe JSON-LD was found in an exported page (error).</summary>
    public const string InvalidJsonLd = "BEVEL123";

    /// <summary>More than one Event node on a page (warning).</summary>
    public const string MultipleEvents = "BEVEL124";

    /// <summary>Event id for a code: the number (<c>BEVEL118</c> → 118) named after the code.</summary>
    public static EventId EventFor(string code) => new(int.Parse(code.AsSpan(5), System.Globalization.CultureInfo.InvariantCulture), code);

    public static string HelpUrl(string code) =>
        $"https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/{code.ToLowerInvariant()}/";

    public static string Format(string code, string message) => FormatAs("error", code, message);

    /// <summary><c>severity CODE: message Help: url</c>, the MSBuild-friendly shape used by the other packages.</summary>
    public static string FormatAs(string severity, string code, string message) => $"{severity} {code}: {message} Help: {HelpUrl(code)}";
}
