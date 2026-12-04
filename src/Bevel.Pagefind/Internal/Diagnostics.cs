using Microsoft.Extensions.Logging;

namespace Bevel.Pagefind.Internal;

/// <summary>
///     Diagnostic codes BEVEL111–BEVEL117, message formatting and log events. Catalog:
///     <c>docs/Bevel.Docs/Data/Diagnostics/diagnostics.yml</c>.
/// </summary>
internal static class Diagnostics
{
    /// <summary>No usable Pagefind binary: unsupported platform, offline with an empty cache, or download failed (error).</summary>
    public const string BinaryUnavailable = "BEVEL111";

    /// <summary>A downloaded archive or cached binary does not match its expected SHA-256 (error).</summary>
    public const string ChecksumMismatch = "BEVEL112";

    /// <summary>A Pagefind version override has no checksum to verify it against (error).</summary>
    public const string UnverifiedOverride = "BEVEL113";

    /// <summary>Pagefind exited with a non-zero code (error).</summary>
    public const string PagefindFailed = "BEVEL114";

    /// <summary>The overridden Pagefind version differs from the tested one and may be incompatible (warning).</summary>
    public const string VersionMayBeIncompatible = "BEVEL115";

    /// <summary>The development server is serving a previously built, possibly stale, index (info).</summary>
    public const string StaleDevIndex = "BEVEL116";

    /// <summary>Invalid Bevel.Pagefind options (error).</summary>
    public const string InvalidOptions = "BEVEL117";

    public static readonly EventId StepEvent = new(1, "PagefindStep");
    public static readonly EventId OutputEvent = new(2, "PagefindOutput");

    /// <summary>Event id for a code: the number (<c>BEVEL114</c> → 114) named after the code.</summary>
    public static EventId EventFor(string code) => new(int.Parse(code.AsSpan(5), System.Globalization.CultureInfo.InvariantCulture), code);

    public static string HelpUrl(string code) =>
        $"https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/{code.ToLowerInvariant()}/";

    public static string Format(string code, string message) => FormatAs("error", code, message);

    /// <summary><c>severity CODE: message Help: url</c>, the MSBuild-friendly shape used by the other packages.</summary>
    public static string FormatAs(string severity, string code, string message) => $"{severity} {code}: {message} Help: {HelpUrl(code)}";
}
