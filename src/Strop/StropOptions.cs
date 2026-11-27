namespace Strop;

/// <summary>
///     Controls how route paths map to static file paths on disk.
/// </summary>
public enum StropOutputStyle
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
///     Configuration options for Strop static page rendering and export.
/// </summary>
public sealed class StropOptions
{
    /// <summary>
    ///     Directory where static site files are exported. <c>null</c> (default) exports into the web root (<c>wwwroot</c>),
    ///     where
    ///     ASP.NET Core static files naturally live. Relative paths are resolved against
    ///     <see cref="Microsoft.Extensions.Hosting.IHostEnvironment.ContentRootPath" />. Strop tracks what it wrote in a
    ///     <c>.strop-output.json</c> manifest and never deletes or overwrites files it did not write.
    /// </summary>
    public string? OutputPath { get; set; }

    /// <summary>
    ///     Controls how extensionless routes map to HTML files on disk.
    /// </summary>
    public StropOutputStyle OutputStyle { get; set; } = StropOutputStyle.DirectoryIndex;

    /// <summary>
    ///     Optional default Razor layout component type applied to static Razor pages that do not specify <c>@layout</c>
    ///     or <see cref="StropNoLayoutAttribute" />.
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
    ///     Deletes files a previous export wrote (listed in the output's <c>.strop-output.json</c> manifest) that the current
    ///     export no longer
    ///     produces. Only manifest-listed files are deleted; nothing else, and never recursively.
    /// </summary>
    public bool CleanOutputDirectory { get; set; } = true;

    /// <summary>
    ///     Forces (true) or disables (false) export mode. When null (default), export mode is detected from
    ///     <c>--strop-build</c> / <c>STROP_BUILD=true</c>. In export mode the host binds no ports, exports on start, and
    ///     stops.
    /// </summary>
    public bool? ExportOnStart { get; set; }

    /// <summary>
    ///     Output directory used in export mode; overrides the one parsed from the command line. Defaults to
    ///     <see cref="OutputPath" />.
    /// </summary>
    public string? ExportOutputPath { get; set; }

    /// <summary>
    ///     Whether Strop runs in development mode, rendering pages live on every request so edits show immediately.
    ///     <para>
    ///         <c>null</c> (default) follows the host environment: <c>IHostEnvironment.IsDevelopment()</c> renders live; every
    ///         other environment
    ///         serves the previously exported files from the web root. <c>true</c>/<c>false</c> override that in every
    ///         environment.
    ///     </para>
    ///     <para>
    ///         Exported files are served <em>inside the Strop endpoint</em>, so authorization (including a fallback policy),
    ///         CORS, rate limiting,
    ///         output caching and other conventions still apply. Only files listed in <c>.strop-output.json</c> whose SHA-256
    ///         still matches are
    ///         served; otherwise the page is rendered live and a warning is logged once per route. Exported files outside the
    ///         web root
    ///         (<see cref="OutputPath" />) are never served. Export mode (<c>--strop-build</c>) always renders.
    ///     </para>
    /// </summary>
    public bool? IsDevelopment { get; set; }
}
