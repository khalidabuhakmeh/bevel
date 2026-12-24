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
///     Controls whether the page URLs Bevel generates end in a trailing slash. Applies to
///     <see cref="ISiteLinks" /> (<c>Links.To</c>/<c>Links.Route</c>), the sitemap and paging redirects.
/// </summary>
public enum BevelTrailingSlash
{
    /// <summary>
    ///     Today's behavior: links follow <see cref="BevelOutputStyle" /> and carry no trailing slash. Both
    ///     <c>/about</c> and <c>/about/</c> are served, and nothing is redirected.
    /// </summary>
    Default = 0,

    /// <summary>
    ///     Links carry no trailing slash (same links as <see cref="Default" />). Bevel page components answer
    ///     <c>/about/</c> with a 301 to <c>/about</c> (see <see cref="BevelOptions.RedirectToCanonicalSlash" />).
    /// </summary>
    Never = 1,

    /// <summary>
    ///     Extensionless page links end in <c>/</c> (<c>/about/</c>); the root and routes with a file extension are
    ///     unchanged. Bevel page components answer <c>/about</c> with a 301 to <c>/about/</c>. Requires
    ///     <see cref="BevelOutputStyle.DirectoryIndex" />; combined with <see cref="BevelOutputStyle.FlatHtml" /> it fails
    ///     with <c>BEVEL137</c>.
    /// </summary>
    Always = 2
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
    ///     Which form of page URL Bevel generates and, unless <see cref="RedirectToCanonicalSlash" /> is off, enforces:
    ///     with or without a trailing slash. Default <see cref="BevelTrailingSlash.Default" /> keeps today's behavior.
    ///     <see cref="BevelTrailingSlash.Always" /> requires <see cref="BevelOutputStyle.DirectoryIndex" /> (<c>BEVEL137</c>).
    /// </summary>
    public BevelTrailingSlash TrailingSlash { get; set; } = BevelTrailingSlash.Default;

    /// <summary>
    ///     When <see cref="TrailingSlash" /> is <see cref="BevelTrailingSlash.Never" /> or
    ///     <see cref="BevelTrailingSlash.Always" />, answer the other form of a page URL with a 301 to the canonical one
    ///     (path base and query string kept). Default true. Has no effect when <see cref="TrailingSlash" /> is
    ///     <see cref="BevelTrailingSlash.Default" />. Covers Bevel page components only: not handler routes (<c>MapStatic(pattern, handler)</c>, <c>MapStaticItems</c>), aliases, the root, routes with
    ///     a file extension, static files, dev tools or endpoints you map yourself.
    /// </summary>
    public bool RedirectToCanonicalSlash { get; set; } = true;

    /// <summary>The <c>BEVEL137</c> message for an invalid <see cref="TrailingSlash" />/<see cref="OutputStyle" /> pair.</summary>
    internal static string TrailingSlashInvalidMessage()
    {
        return DiagnosticLinks.Append(
            "BEVEL137: BevelOptions.TrailingSlash = Always requires OutputStyle = DirectoryIndex; FlatHtml links end in .html. " +
            "Use Never or Default with FlatHtml.", "BEVEL137");
    }

    /// <summary>True when <see cref="TrailingSlash" /> and <see cref="OutputStyle" /> cannot be combined.</summary>
    internal bool IsTrailingSlashInvalid =>
        TrailingSlash == BevelTrailingSlash.Always && OutputStyle == BevelOutputStyle.FlatHtml;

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
    ///     Glob patterns for static files to leave out of the export: files from <see cref="StaticAssetsPath" /> (default
    ///     <c>wwwroot</c>) and from <see cref="AssetFolders" />. Patterns match the file's path in the output (relative to the
    ///     output directory, with <c>/</c>; for an asset folder that includes its <c>RequestPath</c>), ignoring case.
    ///     <c>*</c> matches within a segment and <c>**</c> across segments. A pattern without a <c>/</c> matches at any
    ///     depth (<c>*.map</c>); a pattern ending in <c>/**</c> excludes a folder (<c>js/tests/**</c>). Excluded files are not
    ///     copied and not listed in <c>.bevel-output.json</c>; a copy a previous export wrote is removed as stale. Pages
    ///     are never affected (use <c>ExcludeFromStaticExport()</c>), and live serving is unchanged: the files are still
    ///     served by the running app. Default: empty (nothing excluded).
    /// </summary>
    public IList<string> ExcludeAssets { get; } = new List<string>();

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

    private Uri? _siteUrl;

    /// <summary>
    ///     Public origin of the deployed site, for example <c>https://example.com</c>. Used where an absolute URL is
    ///     required: <see cref="ISiteLinks.AbsoluteUrl(string)" />, <see cref="BevelSeoExtensions.MapSitemap" /> and
    ///     <see cref="BevelSeoExtensions.MapRobots(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder, string, string?, IEnumerable{string}?)" />. Default: <c>null</c> (none).
    ///     <para>
    ///         Must be an absolute <c>http</c> or <c>https</c> URL. Only the scheme and host (and port) are used; a path in
    ///         the value is ignored, because the sub-path of the site is <see cref="PathBase" />
    ///         (<c>SiteUrl = "https://me.github.io"</c> with <c>PathBase = "/repo"</c>).
    ///     </para>
    /// </summary>
    public string? SiteUrl
    {
        get => _siteUrl?.GetLeftPart(UriPartial.Authority);
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                _siteUrl = null;
                return;
            }

            if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new ArgumentException(
                    $"BevelOptions.SiteUrl '{value}' must be an absolute http or https URL such as 'https://example.com'.",
                    nameof(value));
            _siteUrl = uri;
        }
    }

    /// <summary>
    ///     Steps that run after a successful export (for example a search indexer or a link checker), in order, before the
    ///     steps registered with <see cref="BevelExtensions.AddBevelExportStep{TStep}" />. A step that throws fails the
    ///     export (non-zero exit code with <c>--bevel-build</c>); the files are already written at that point. Steps run
    ///     one at a time while the export holds the output directory lock.
    /// </summary>
    public IList<Func<BevelExportContext, CancellationToken, Task>> AfterExport { get; } =
        new List<Func<BevelExportContext, CancellationToken, Task>>();

    /// <summary>
    ///     Prefixes root-relative <c>href</c>, <c>src</c>, <c>srcset</c>, <c>action</c> and <c>poster</c> values in the HTML
    ///     that Bevel renders (pages and <see cref="BevelResults.Html" />) with <see cref="PathBase" />, live and on export.
    ///     Default: <c>false</c> (opt-in). Use it when HTML comes from content, such as Markdown rendered to a
    ///     <c>MarkupString</c>, that cannot call <see cref="ISiteLinks" />.
    ///     <para>
    ///         Only values that start with a single <c>/</c> change. Absolute URLs, <c>//host</c>, fragments (<c>#x</c>),
    ///         <c>mailto:</c>, relative paths and values already starting with the path base are left alone, so it never
    ///         double-prefixes. Attributes inside <c>script</c>, <c>style</c> and comments, and escaped text such as code
    ///         samples, are not touched. A route that genuinely begins with the path base (<c>/repo/x</c> with
    ///         <c>PathBase = "/repo"</c>) is indistinguishable from an already-prefixed link and is not prefixed.
    ///     </para>
    ///     <para>For one string only, call <see cref="ISiteLinks.RewriteHtmlLinks(string)" />.</para>
    /// </summary>
    public bool RewriteHtmlLinks { get; set; }

    /// <summary>
    ///     Development-only dev tools: toolbar, <c>/_bevel</c> page and JSON API. On by default in the Development
    ///     environment; never active in other environments or during an export. See <see cref="BevelDevToolsOptions" />.
    /// </summary>
    public BevelDevToolsOptions DevTools { get; } = new();

    /// <summary>
    ///     Opt-in production asset content-hash fingerprinting (<c>{name}.{hash}.{ext}</c>) for CSS, JS, fonts, and
    ///     opted-in routes. Disabled by default and never active in Development.
    /// </summary>
    public BevelAssetFingerprintingOptions Fingerprinting { get; } = new();

    private string _pathBase = "";

    /// <summary>
    ///     URL prefix of the site when it is hosted under a sub-path (e.g. <c>/repo</c> on GitHub Pages). Default: empty
    ///     (none). Normalized to <c>/segment[/segment]</c> with no trailing slash; <c>"/"</c> and empty mean none. Values
    ///     containing <c>?</c>, <c>#</c>, <c>{</c> or <c>}</c> are rejected.
    ///     <para>
    ///         Only <em>links</em> get the prefix (<see cref="ISiteLinks.To(object)" />, <see cref="ISiteLinks.Asset" />);
    ///         exported files are laid out unprefixed (<c>posts/x/index.html</c>, not <c>repo/posts/x/index.html</c>), and
    ///         the export renders with <c>HttpRequest.PathBase</c> set to this value. Hand-written <c>href</c>s are not
    ///         rewritten; use <c>Links.To</c>, <c>Links.Route</c> or <c>Links.Asset</c>, or enable <c>RewriteHtmlLinks</c> for HTML you do not control.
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

    /// <summary>
    ///     The base links are written with: the configured one wins; otherwise, outside an export, the current request's
    ///     <c>PathBase</c>. The single rule behind <c>ISiteLinks.Asset</c> and image source resolution.
    /// </summary>
    public static string Effective(string configured, bool exportActive, Microsoft.AspNetCore.Http.HttpContext? http)
    {
        if (configured.Length > 0 || exportActive) return configured;
        var requestBase = http?.Request.PathBase.Value;
        return string.IsNullOrEmpty(requestBase) ? "" : Normalize(requestBase);
    }

    /// <summary>Prefixes <paramref name="url" /> (root-relative) with <paramref name="pathBase" />.</summary>
    public static string Apply(string pathBase, string url)
    {
        if (pathBase.Length == 0) return url;
        return url == "/" ? pathBase + "/" : pathBase + url;
    }
}
