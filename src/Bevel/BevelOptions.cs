namespace Bevel;

/// <summary>
///     Controls how route paths map to static file paths on disk.
/// </summary>
public enum BevelOutputStyle
{
    /// <summary>
    ///     Maps clean routes like <c>/about</c> to <c>about/index.html</c>.
    ///     Routes whose last segment has a file extension (e.g. <c>/rss.xml</c>, <c>/404.html</c>) are written verbatim.
    /// </summary>
    DirectoryIndex = 0,

    /// <summary>
    ///     Maps clean routes like <c>/about</c> to <c>about.html</c>.
    ///     Root <c>/</c> still maps to <c>index.html</c>, and routes with file extensions are written verbatim.
    /// </summary>
    FlatHtml = 1
}

/// <summary>
///     Configuration options for Bevel static page rendering and export.
/// </summary>
public sealed class BevelOptions
{
    /// <summary>
    ///     Directory where static site files are exported. <c>null</c> (default) exports into the web root (<c>wwwroot</c>),
    ///     where
    ///     ASP.NET Core static files naturally live. Relative paths are resolved against
    ///     <see cref="Microsoft.Extensions.Hosting.IHostEnvironment.ContentRootPath" />. Bevel tracks what it wrote in a
    ///     <c>.bevel-output.json</c> manifest and never deletes or overwrites files it did not write.
    /// </summary>
    public string? OutputPath { get; set; }

    /// <summary>
    ///     Logs what Bevel processed (datasets, routes, export; see <see cref="BevelStats" />) as one multi-line
    ///     <c>Information</c> message under the <c>Bevel</c> category: once after the app starts, and once after an export
    ///     (<c>--bevel-build</c> / <see cref="ExportOnStart" />). Default false: nothing is logged.
    /// </summary>
    public bool LogStats { get; set; }

    /// <summary>
    ///     Controls how extensionless routes map to HTML files on disk.
    /// </summary>
    public BevelOutputStyle OutputStyle { get; set; } = BevelOutputStyle.DirectoryIndex;

    /// <summary>
    ///     Optional default Razor layout component type applied to static Razor pages that do not specify <c>@layout</c>
    ///     or <see cref="NoLayoutAttribute" />.
    /// </summary>
    public Type? DefaultLayout { get; set; }

    /// <summary>
    ///     Prepends <c>&lt;!DOCTYPE html&gt;</c> when rendered Razor output begins with <c>&lt;html</c> without a doctype.
    /// </summary>
    public bool PrependDoctype { get; set; } = true;

    /// <summary>
    ///     Copies static assets from <see cref="StaticAssetsPath" /> (defaults to <c>wwwroot</c>) during static export
    ///     when the export target differs from the assets directory.
    /// </summary>
    public bool CopyStaticAssets { get; set; } = true;

    /// <summary>
    ///     Optional path to static assets copied during export. Defaults to the host's web root (<c>wwwroot</c>).
    /// </summary>
    public string? StaticAssetsPath { get; set; }

    /// <summary>
    ///     Deletes files a previous export wrote (listed in the output's <c>.bevel-output.json</c> manifest) that the current
    ///     export no longer
    ///     produces. Only manifest-listed files are deleted; nothing else, and never recursively.
    /// </summary>
    public bool CleanOutputDirectory { get; set; } = true;

    /// <summary>
    ///     Maximum number of pages rendered at the same time during a static export. <c>null</c> (default) uses
    ///     <c>Math.Clamp(Environment.ProcessorCount / 2, 1, 8)</c>; <c>1</c> renders one page at a time (the escape
    ///     hatch when page code or services are not thread-safe). Must be at least 1. The exported files and the
    ///     <c>.bevel-output.json</c> manifest are identical for every value.
    ///     <para>
    ///         With more than one, several pages render concurrently, each in its own DI scope and request, so page
    ///         components and the services they use (singletons, static caches) must be thread-safe.
    ///     </para>
    /// </summary>
    public int? ExportParallelism { get; set; }

    /// <summary>The degree of parallelism an export uses; throws when <see cref="ExportParallelism" /> is below 1.</summary>
    internal int EffectiveExportParallelism()
    {
        if (ExportParallelism is { } p)
        {
            if (p < 1)
                throw new InvalidOperationException(
                    $"BevelOptions.ExportParallelism must be at least 1 (was {p}). Use 1 to render pages one at a time, or leave it unset for the default.");
            return p;
        }

        return Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
    }

    /// <summary>
    ///     Forces (true) or disables (false) export mode. When null (default), export mode is detected from
    ///     <c>--bevel-build</c> / <c>BEVEL_BUILD=true</c>. In export mode the host binds no ports, exports on start, and
    ///     stops.
    /// </summary>
    public bool? ExportOnStart { get; set; }

    /// <summary>
    ///     Output directory used in export mode; overrides the one parsed from the command line. Defaults to
    ///     <see cref="OutputPath" />.
    /// </summary>
    public string? ExportOutputPath { get; set; }

    /// <summary>
    ///     Whether Bevel runs in development mode, rendering pages live on every request so edits show immediately.
    ///     <para>
    ///         <c>null</c> (default) follows the host environment: <c>IHostEnvironment.IsDevelopment()</c> renders live; every
    ///         other environment
    ///         serves the previously exported files from the web root. <c>true</c>/<c>false</c> override that in every
    ///         environment.
    ///     </para>
    ///     <para>
    ///         Exported files are served <em>inside the Bevel endpoint</em>, so authorization (including a fallback policy),
    ///         CORS, rate limiting,
    ///         output caching and other conventions still apply. Only files listed in <c>.bevel-output.json</c> whose SHA-256
    ///         still matches are
    ///         served; otherwise the page is rendered live and a warning is logged once per route. Exported files outside the
    ///         web root
    ///         (<see cref="OutputPath" />) are never served. Export mode (<c>--bevel-build</c>) always renders.
    ///     </para>
    /// </summary>
    public bool? IsDevelopment { get; set; }

    /// <summary>
    ///     Folders of files (images, diagrams) served live and copied on export as they are, for example
    ///     <c>new("Data/Posts", "/posts", "*.png", "*.svg")</c>. Only files matching the patterns are served or exported.
    ///     Bevel serves them with static-file middleware in every environment (source of truth: the source folder), and the
    ///     export copies the same files to <c>RequestPath/relative/path</c>, listed in <c>.bevel-output.json</c>. Not data
    ///     inputs: the prebuild ignores them. Validated at startup and on export.
    /// </summary>
    public IList<BevelAssetFolder> AssetFolders { get; } = new List<BevelAssetFolder>();

    private string _pathBase = "";

    /// <summary>
    ///     URL prefix of the site when it is hosted under a sub-path (e.g. <c>/repo</c> on GitHub Pages). Default: empty
    ///     (none). Normalised to <c>/segment[/segment]</c> with no trailing slash; <c>"/"</c> and empty mean none. Values
    ///     containing <c>?</c>, <c>#</c>, <c>{</c> or <c>}</c> are rejected.
    ///     <para>
    ///         Only <em>links</em> get the prefix (<see cref="ISiteLinks.To(object)" />, <see cref="ISiteLinks.Asset" />);
    ///         exported files are laid out unprefixed (<c>posts/x/index.html</c>, not <c>repo/posts/x/index.html</c>), and
    ///         the export renders with <c>HttpRequest.PathBase</c> set to this value. Hand-written <c>href</c>s are not
    ///         rewritten; use <c>&lt;base href="@Links.Asset("/")"&gt;</c> if you need that.
    ///     </para>
    ///     <para>
    ///         When set, it wins over <c>HttpRequest.PathBase</c> (no double prefix). When empty, live requests use the
    ///         request's <c>PathBase</c>. Bevel never calls <c>UsePathBase</c>: when serving live under a sub-path, call
    ///         <c>app.UsePathBase("/repo")</c> yourself (routing and exported-file serving then see unprefixed paths).
    ///         <see cref="BevelRouteInfo.Path" /> stays route-relative (never prefixed).
    ///     </para>
    /// </summary>
    public string PathBase
    {
        get => _pathBase;
        set => _pathBase = BevelPathBase.Normalize(value);
    }
}

internal static class BevelPathBase
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var v = value.Trim();
        if (v.IndexOfAny(['?', '#', '{', '}']) >= 0)
            throw new ArgumentException(
                $"BevelOptions.PathBase '{value}' must not contain '?', '#', '{{' or '}}'.", nameof(value));
        v = v.Trim('/');
        if (v.Length == 0) return "";
        if (v.Contains("//", StringComparison.Ordinal))
            throw new ArgumentException($"BevelOptions.PathBase '{value}' must not contain empty segments.",
                nameof(value));
        return "/" + v;
    }

    /// <summary>Prefixes <paramref name="url" /> (root-relative) with <paramref name="pathBase" />.</summary>
    public static string Apply(string pathBase, string url)
    {
        if (pathBase.Length == 0) return url;
        return url == "/" ? pathBase + "/" : pathBase + url;
    }
}
